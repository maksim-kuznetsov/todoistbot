namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class TasksCommandHandlerTests
{
    [Fact]
    public async Task Tasks_WithoutBinding_OffersLink()
    {
        var context = new TaskTestContext();
        context.BindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tasks_EmptyList_ShowsEmptyStateWithoutKeyboard()
    {
        var context = new TaskTestContext();
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>([]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>([]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Активных задач нет")),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendTextWithKeyboardAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tasks_Success_ShowsFirstPageSavesViewAndSorts()
    {
        // Фича 005: список фильтруется по эффективному проекту; выбран «work».
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "work";
        var tasks = new List<TodoistTask>
        {
            TaskTestContext.Task("later", "Позже", "work", 1, new TodoistDue("2026-12-13", null, false)),
            TaskTestContext.Task("earlier", "Раньше", "work", 4, new TodoistDue("2026-12-12", null, false)),
            TaskTestContext.Task("no-due", "Без срока", "work", 1),
            TaskTestContext.Task("other-project", "Чужой проект", "other", 1, new TodoistDue("2026-12-11", null, false)),
        };
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(tasks));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(
                [new TodoistProject("work", "Работа", false), new TodoistProject("other", "Другой", false)]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Показаны 1–3") && text.Contains("Раньше") && !text.Contains("Чужой проект")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());

        var saved = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        saved.IsSuccess.Should().BeTrue();
        saved.Value.TodoistAccountId.Should().Be("todoist-account");
        saved.Value.Items.Select(item => item.TaskId)
            .Should().ContainInOrder("earlier", "later", "no-due");
        saved.Value.ProjectFilterId.Should().Be("work");
        saved.Value.ProjectName.Should().Be("Работа");
        saved.Value.IsInbox.Should().BeFalse();
    }

    [Fact]
    public async Task Tasks_MoreThanPageSize_UsesPagination()
    {
        var context = new TaskTestContext();
        var tasks = Enumerable.Range(1, 12)
            .Select(index => TaskTestContext.Task($"task-{index}", $"Задача {index}"))
            .ToList();
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(tasks));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>([]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Показаны 1–10") && !text.Contains("11. Задача 11")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tasks_ListUnavailable_ShowsFriendlyMessage()
    {
        var context = new TaskTestContext();
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TodoistTask>>(TaskErrors.ListUnavailable));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Не удалось загрузить задачи")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tasks_RateLimited_ShowsFriendlyMessage()
    {
        var context = new TaskTestContext();
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TodoistTask>>(TodoistErrors.RateLimited));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>([]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Слишком много запросов")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tasks_SaveFailure_RemovesButtonsAndExplains()
    {
        var context = new TaskTestContext();
        context.ViewStore.FailSave = true;
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(
                [TaskTestContext.Task("task-1", "Задача")]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>([]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).TryEditTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<string>(text => text.Contains("кнопки временно недоступны")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tasks_ProjectFailure_DoesNotShowPartialList()
    {
        var context = new TaskTestContext();
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(
                [TaskTestContext.Task("task-1", "Задача")]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TodoistProject>>(TaskErrors.ListUnavailable));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.DidNotReceive().SendTextWithKeyboardAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Не удалось загрузить задачи")),
            Arg.Any<CancellationToken>());
    }

    // ===== Фича 005: фильтрация /tasks по эффективному проекту =====

    private static TodoistProject InboxProject => new("inbox", "Inbox", true);
    private static TodoistProject WorkProject => new("work", "Работа", false);

    [Fact]
    public async Task Tasks_NoSelection_ShowsOnlyInboxProject_NotAllProjects()
    {
        var context = new TaskTestContext();
        var tasks = new List<TodoistTask>
        {
            TaskTestContext.Task("inbox-task", "Вход", "inbox", 1),
            TaskTestContext.Task("no-project", "Без проекта", null, 1),
            TaskTestContext.Task("work-task", "Работа", "work", 1),
        };
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<TodoistTask>>(tasks));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>([InboxProject, WorkProject]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(t => t.Contains("Входящие") && t.Contains("Вход") && t.Contains("Без проекта") && !t.Contains("Работа")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(), Arg.Any<CancellationToken>());
        var saved = await context.ViewStore.GetAsync(TelegramUserId.From(TaskTestContext.TelegramUserIdValue), TaskTestContext.MessageId, CancellationToken.None);
        saved.Value.IsInbox.Should().BeTrue();
        saved.Value.ProjectFilterId.Should().Be("inbox");
        saved.Value.ProjectName.Should().Be("Входящие");
    }

    [Fact]
    public async Task Tasks_ExplicitInboxSelection_EqualsNoSelection()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "inbox";
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>([TaskTestContext.Task("t", "X", "inbox", 1), TaskTestContext.Task("w", "Y", "work", 1)]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<TodoistProject>>([InboxProject, WorkProject]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(t => t.Contains("X") && !t.Contains("Y")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Tasks_SelectedProject_ShowsOnlyThatProject_AndCarriesProjectName()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "work";
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(
            [
                TaskTestContext.Task("a", "Рабочая", "work", 1),
                TaskTestContext.Task("b", "Домашняя", "inbox", 1),
                TaskTestContext.Task("c", "Чужая", "other", 1),
            ]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>([InboxProject, WorkProject, new TodoistProject("other", "Другой", false)]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(t => t.Contains("Проект «Работа»") && t.Contains("Рабочая") && !t.Contains("Домашняя") && !t.Contains("Чужая")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(), Arg.Any<CancellationToken>());
        var saved = await context.ViewStore.GetAsync(TelegramUserId.From(TaskTestContext.TelegramUserIdValue), TaskTestContext.MessageId, CancellationToken.None);
        saved.Value.ProjectFilterId.Should().Be("work");
        saved.Value.ProjectName.Should().Be("Работа");
        saved.Value.IsInbox.Should().BeFalse();
    }

    [Fact]
    public async Task Tasks_SelectedProjectUnavailable_ProjectUnavailable_NoSilentFallback_NoPartial_NoReset()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "ghost";
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>([TaskTestContext.Task("a", "X", "inbox", 1)]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<TodoistProject>>([InboxProject, WorkProject]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(t => t.Contains("Выбранный проект недоступен") && t.Contains("/project")),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendTextWithKeyboardAsync(
            Arg.Any<TelegramUserId>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(), Arg.Any<CancellationToken>());
        context.User.SelectedProjectId.Should().Be("ghost"); // выбор не сбрасывается автоматически
    }

    [Fact]
    public async Task Tasks_SelectedProjectRenamed_FilterKeepsId_ShowsActualName()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "work";
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>([TaskTestContext.Task("a", "X", "work", 1)]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>([InboxProject, new TodoistProject("work", "Новое имя", false)]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(t => t.Contains("Новое имя") && t.Contains("X")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(), Arg.Any<CancellationToken>());
        context.User.SelectedProjectId.Should().Be("work");
    }

    [Fact]
    public async Task Tasks_DoesNotChangeSelectionOrDialogState()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "work";
        context.User.State = TodoistBot.Domain.Enums.DialogState.AwaitingUnlinkConfirmation;
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<TodoistTask>>([]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<TodoistProject>>([InboxProject, WorkProject]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        context.User.SelectedProjectId.Should().Be("work");
        context.User.State.Should().Be(TodoistBot.Domain.Enums.DialogState.AwaitingUnlinkConfirmation);
    }

    [Fact]
    public async Task Tasks_EmptySelectedProject_ShowsEmptyForThatProject_NotOtherProjects()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "work";
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<TodoistTask>>([TaskTestContext.Task("a", "X", "inbox", 1)]));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<TodoistProject>>([InboxProject, WorkProject]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(t => t.Contains("Активных задач нет") && t.Contains("Работа") && !t.Contains("X")),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendTextWithKeyboardAsync(
            Arg.Any<TelegramUserId>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(), Arg.Any<CancellationToken>());
    }
}