namespace TodoistBot.UnitTests.Tasks;

using System.Text;
using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class AddTaskFromListServiceTests
{
    [Fact]
    public async Task Handle_Success_CreatesTaskDeletesTextAndRefreshesSameMessage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context);
        await SetTargetAsync(context);
        ConfigureCreate(context, "task-id", "купить молоко");
        ConfigureTasks(context, ("task-id", "купить молоко"), ("task-2", "Вторая"));

        await context.AddFromListService.HandleAsync(
            context.Context("купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            "access", "купить молоко", null, Arg.Any<CancellationToken>());
        await context.Sender.Received(1).TryDeleteMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue), 1001, Arg.Any<CancellationToken>());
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
        await context.Sender.DidNotReceive().SendTextWithUrlButtonAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_StaleSnapshot_RebuildsTargetMessage()
    {
        var context = new TaskTestContext();
        await SetTargetAsync(context);
        ConfigureCreate(context, "task-id", "купить молоко");
        ConfigureTasks(context, ("task-id", "купить молоко"));

        await context.AddFromListService.HandleAsync(
            context.Context("купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendTextWithUrlButtonAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_NoOpenList_ConfirmsCreation()
    {
        var context = new TaskTestContext();
        ConfigureCreate(context, "task-id", "купить молоко");

        await context.AddFromListService.HandleAsync(
            context.Context("купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("купить молоко")),
            AddMessages.ButtonText,
            "https://app.todoist.com/app/task/task-id",
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_EmptyText_ShowsHintAndKeepsMode()
    {
        var context = new TaskTestContext();

        await context.AddFromListService.HandleAsync(context.Context("   "), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("пуст")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_TooLongText_ShowsHint()
    {
        var context = new TaskTestContext();
        var text = new string('а', 501);

        await context.AddFromListService.HandleAsync(context.Context(text), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(message => message.Contains("500") && message.Contains("501")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_UnavailableProject_ShowsErrorAndDoesNotCreate()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "gone";
        context.ApiClient
            .GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(
                new List<TodoistProject> { new("inbox", "Inbox", true) }));

        await context.AddFromListService.HandleAsync(context.Context("купить молоко"), CancellationToken.None);

        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("недоступен")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_CreateFails_ShowsErrorAndKeepsList()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context);
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TodoistErrors.RateLimited));

        await context.AddFromListService.HandleAsync(
            context.Context("купить молоко", messageId: 1001),
            CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Слишком")),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryDeleteMessageAsync(
            Arg.Any<TelegramUserId>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_EditFails_ReplacesStaleListWithoutDuplicate()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context);
        await SetTargetAsync(context);
        ConfigureCreate(context, "task-id", "купить молоко");
        ConfigureTasks(context, ("task-id", "купить молоко"));
        context.Sender
            .TryEditRichMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<TelegramRichMessage>(),
                Arg.Any<TelegramRichFallback>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Failure(new Error("telegram.edit_failed", "Не удалось обновить сообщение.")));

        await context.AddFromListService.HandleAsync(
            context.Context("купить молоко", messageId: 1001),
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
        await context.Sender.DidNotReceive().SendTextWithUrlButtonAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    private static Task SetTargetAsync(TaskTestContext context)
        => context.AddTargetStore.SetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);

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

    private static string RichText(TelegramRichMessage message)
    {
        var builder = new StringBuilder();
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
