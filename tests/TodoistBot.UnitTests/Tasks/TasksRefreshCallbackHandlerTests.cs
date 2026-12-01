namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class TasksRefreshCallbackHandlerTests
{
    [Fact]
    public async Task Refresh_EditsSameMessageAndUpdatesSnapshot()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, itemCount: 1, pageIndex: 0);
        ConfigureTasks(context, ("new-1", "Новая 1"), ("new-2", "Новая 2"), ("new-3", "Новая 3"));

        await context.RefreshHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Refresh),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<TelegramRichMessage>(message => RichText(message).Contains("Новая 1") && RichText(message).Contains("Новая 3")),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().SendTextWithKeyboardAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());

        var view = await LoadViewAsync(context);
        view.Value.Items.Select(item => item.TaskId).Should().ContainInOrder("new-1", "new-2", "new-3");
        view.Value.MessageId.Should().Be(TaskTestContext.MessageId);
    }

    [Fact]
    public async Task Refresh_Empty_EditsNoticeAndRemovesSnapshot()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, itemCount: 3, pageIndex: 0);
        ConfigureTasks(context);

        await context.RefreshHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Refresh),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<TelegramRichMessage>(message => RichText(message).Contains("Активных задач нет")),
            Arg.Is<TelegramRichFallback>(fallback => fallback.Text.Contains("Активных задач нет")),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TodoistBot.Application.Todoist.Tasks.List.TasksMessages.Refreshed,
            Arg.Any<CancellationToken>());

        var view = await LoadViewAsync(context);
        view.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Refresh_LoadFailure_KeepsListAndReportsFriendlyMessage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, itemCount: 2, pageIndex: 0);
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TodoistTask>>(TaskErrors.ListUnavailable));

        await context.RefreshHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Refresh),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            Arg.Is<string>(text => text.Contains("Не удалось загрузить задачи")),
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());

        var view = await LoadViewAsync(context);
        view.IsSuccess.Should().BeTrue();
        view.Value.Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task Refresh_ClampsPageToValidRange()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, itemCount: 45, pageIndex: 2);
        ConfigureTasks(context, ("only", "Единственная"));

        await context.RefreshHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Refresh),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());

        var view = await LoadViewAsync(context);
        view.Value.PageIndex.Should().Be(0);
    }

    [Fact]
    public async Task Refresh_AfterAccountChange_ReportsExpiredWithoutEdit()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, itemCount: 2, pageIndex: 0, accountId: "other-account");

        await context.RefreshHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Refresh),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TaskErrors.ViewExpired.Message,
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Refresh_WithExpiredView_RebuildsListInPlace()
    {
        var context = new TaskTestContext();

        await context.RefreshHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Refresh),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TodoistBot.Application.Todoist.Tasks.List.TasksMessages.Refreshed,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }

    private static void ConfigureTasks(TaskTestContext context, params (string Id, string Title)[] tasks)
    {
        var todoistTasks = tasks
            .Select(task => TaskTestContext.Task(task.Id, task.Title))
            .ToList();
        context.ApiClient.GetActiveTasksAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(todoistTasks));
    }

    private static async Task SeedViewAsync(
        TaskTestContext context,
        int itemCount,
        int pageIndex,
        string accountId = "todoist-account")
    {
        var items = Enumerable.Range(1, itemCount)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}"))
            .ToList();
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            accountId,
            TaskTestContext.MessageId,
            pageIndex,
            context.TimeProvider.GetUtcNow(),
            items);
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
