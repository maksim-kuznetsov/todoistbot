namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class AddCommandHandlerTests
{
    [Fact]
    public async Task Add_WithoutBinding_OffersLinkAndDoesNotCallTodoist()
    {
        var context = new TaskTestContext();
        context.BindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_WithInvalidBinding_OffersRelink()
    {
        var context = new TaskTestContext(activeBinding: false);

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("/add")]
    [InlineData("/add   ")]
    public async Task Add_WithoutText_ReturnsHint(string command)
    {
        var context = new TaskTestContext();

        await context.AddHandler.HandleAsync(context.Context(command), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("текст задачи")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_TooLongText_IsRejectedWithoutTodoistCall()
    {
        var context = new TaskTestContext();
        var text = new string('а', 501);

        await context.AddHandler.HandleAsync(context.Context("/add " + text), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(message => message.Contains("500") && message.Contains("501")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_Success_ConfirmsTitleAndLink_NoSelection_GoesToInbox()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync("access", "купить молоко", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "купить молоко")));

        await context.AddHandler.HandleAsync(context.Context("/add купить молоко"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            "access",
            "купить молоко",
            null,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("купить молоко") && text.Contains("Входящих")),
            AddMessages.ButtonText,
            "https://app.todoist.com/app/task/task-id",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_SelectedProject_CreatesInProject()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1"; // data-model.md User.SelectedProjectId
        context.ApiClient
            .GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject>
            {
                new("inbox", "Inbox", true),
                new("p1", "Работа", false),
            }));
        context.ApiClient
            .CreateTaskAsync("access", "купить молоко", "p1", Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "купить молоко", projectId: "p1")));

        await context.AddHandler.HandleAsync(context.Context("/add купить молоко"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync("access", "купить молоко", "p1", Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Работа")),
            AddMessages.ButtonText,
            "https://app.todoist.com/app/task/task-id",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_UnavailableSelectedProject_DoesNotCreateTaskAndNoSilentInbox()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "gone";
        context.ApiClient
            .GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));

        await context.AddHandler.HandleAsync(context.Context("/add купить молоко"), CancellationToken.None);

        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("недоступен") && text.Contains("/project")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_SlashText_IsSentAsTaskContent()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync("access", "/help - не команда", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "/help - не команда")));

        await context.AddHandler.HandleAsync(
            context.Context("/add /help - не команда"),
            CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            "access",
            "/help - не команда",
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_RateLimited_ShowsFriendlyMessage()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TodoistErrors.RateLimited));

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Слишком")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_Timeout_ReportsUncertainResultWithoutRetry()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TaskErrors.CreationUncertain));

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Не удалось подтвердить")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_InsufficientScope_OffersRelink()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TaskErrors.InsufficientScope));

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("прав") && text.Contains("/link")),
            Arg.Any<CancellationToken>());
    }

    // ===== Фича 010: удаление команды и обновление открытого списка =====

    [Fact]
    public async Task Add_WithMessageId_DeletesCommandMessage()
    {
        var context = new TaskTestContext();
        ConfigureCreate(context, "task-id", "купить молоко");

        await context.AddHandler.HandleAsync(
            context.Context("/add купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.Received(1).TryDeleteMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            1001,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_WithoutMessageId_DoesNotDeleteCommandMessage()
    {
        var context = new TaskTestContext();
        ConfigureCreate(context, "task-id", "купить молоко");

        await context.AddHandler.HandleAsync(context.Context("/add купить молоко"), CancellationToken.None);

        await context.Sender.DidNotReceive().TryDeleteMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_Rejected_StillDeletesCommandMessage()
    {
        var context = new TaskTestContext();

        await context.AddHandler.HandleAsync(context.Context("/add", messageId: 1001), CancellationToken.None);

        await context.Sender.Received(1).TryDeleteMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            1001,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_WithOpenList_RefreshesSameMessageWithoutNewList()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context);
        ConfigureCreate(context, "task-id", "купить молоко");
        ConfigureTasks(context, ("task-id", "купить молоко"), ("task-2", "Вторая"));

        await context.AddHandler.HandleAsync(
            context.Context("/add купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<TelegramRichMessage>(message => RichText(message).Contains("купить молоко")),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        // Фича 010: подтверждение не публикуется, когда открытый список обновлён.
        await context.Sender.DidNotReceive().SendTextWithUrlButtonAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());

        var view = await LoadViewAsync(context);
        view.IsSuccess.Should().BeTrue();
        view.Value.Items.Select(item => item.TaskId).Should().BeEquivalentTo(new[] { "task-id", "task-2" });
    }

    [Fact]
    public async Task Add_WithoutOpenList_DoesNotEditListButConfirms()
    {
        var context = new TaskTestContext();
        ConfigureCreate(context, "task-id", "купить молоко");

        await context.AddHandler.HandleAsync(
            context.Context("/add купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        // Без открытого списка подтверждение публикуется (иначе пользователь не увидит результата).
        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("купить молоко")),
            AddMessages.ButtonText,
            "https://app.todoist.com/app/task/task-id",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_OpenListEditFails_DeletesStaleAndSendsNewList()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context);
        ConfigureCreate(context, "task-id", "купить молоко");
        ConfigureTasks(context, ("task-id", "купить молоко"));
        context.Sender.TryEditRichMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<TelegramRichMessage>(),
                Arg.Any<TelegramRichFallback>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Failure(new Error("telegram.edit_failed", "Не удалось обновить сообщение.")));

        await context.AddHandler.HandleAsync(
            context.Context("/add купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.Received(1).TryDeleteMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        // Список заменён — отдельное подтверждение не нужно.
        await context.Sender.DidNotReceive().SendTextWithUrlButtonAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_OpenListLoadFails_KeepsListAndConfirms()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context);
        ConfigureCreate(context, "task-id", "купить молоко");
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TodoistTask>>(TaskErrors.ListUnavailable));

        await context.AddHandler.HandleAsync(
            context.Context("/add купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        // Список обновить не удалось — показываем подтверждение.
        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Any<string>(),
            AddMessages.ButtonText,
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());

        var view = await LoadViewAsync(context);
        view.IsSuccess.Should().BeTrue();
    }

    private static void ConfigureCreate(TaskTestContext context, string id, string title)
    {
        context.ApiClient
            .CreateTaskAsync("access", title, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task(id, title)));
    }

    private static void ConfigureTasks(TaskTestContext context, params (string Id, string Title)[] tasks)
    {
        var todoistTasks = tasks
            .Select(task => TaskTestContext.Task(task.Id, task.Title))
            .ToList();
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(todoistTasks));
    }

    private static async Task SeedViewAsync(TaskTestContext context)
    {
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            0,
            context.TimeProvider.GetUtcNow(),
            [TaskTestContext.Item("task-1", "Задача 1")]);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);
    }

    private static Task<Result<TaskListView>> LoadViewAsync(TaskTestContext context)
        => context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);

    private static string RichText(TelegramRichMessage message)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var paragraph in message.Paragraphs)
        {
            foreach (var inline in paragraph.Inlines)
            {
                switch (inline)
                {
                    case TelegramRichText text:
                        builder.Append(text.Text);
                        break;
                    case TelegramRichBold bold:
                        builder.Append(bold.Text);
                        break;
                    case TelegramRichMuted muted:
                        builder.Append(muted.Text);
                        break;
                }
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }
}
