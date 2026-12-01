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
        var context = new TaskTestContext();
        var tasks = new List<TodoistTask>
        {
            TaskTestContext.Task("later", "Позже", "work", 1, new TodoistDue("2026-12-13", null, false)),
            TaskTestContext.Task("earlier", "Раньше", "work", 4, new TodoistDue("2026-12-12", null, false)),
            TaskTestContext.Task("no-due", "Без срока", null, 1),
        };
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(tasks));
        context.ApiClient.GetProjectsAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(
                [new TodoistProject("work", "Работа", false)]));

        await context.TasksHandler.HandleAsync(context.Context("/tasks"), CancellationToken.None);

        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Показаны 1–3") && text.Contains("Раньше")),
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
}
