namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.Complete;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class CompleteTaskCallbackHandlerTests
{
    [Fact]
    public async Task Complete_Success_ClosesUpdatesViewAndMessage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: false);
        context.ApiClient
            .CloseTaskAsync("access", "task-1", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.ApiClient.Received(1).CloseTaskAsync("access", "task-1", Arg.Any<CancellationToken>());
        await context.Sender.Received(1).TryEditTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<string>(text => text.Contains("✅ 1. Первая")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.Completed,
            Arg.Any<CancellationToken>());

        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.Items.Single(item => item.TaskId == "task-1").IsCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task Complete_AlreadyCompleted_DoesNotCallTodoist()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: true);

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.ApiClient.DidNotReceive().CloseTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.AlreadyCompleted,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_TaskNotInView_DoesNotCallTodoist()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: false);

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("foreign-task")),
            CancellationToken.None);

        await context.ApiClient.DidNotReceive().CloseTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TaskErrors.NotInView.Message,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_Todoist404_MarksCompletedAndReportsMissing()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: false);
        context.ApiClient
            .CloseTaskAsync("access", "task-1", Arg.Any<CancellationToken>())
            .Returns(Result.Failure(TaskErrors.TaskNotFound));

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TaskErrors.TaskNotFound.Message,
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.Items.Single(item => item.TaskId == "task-1").IsCompleted.Should().BeTrue();
    }

    [Fact]
    public async Task Complete_AfterAccountChange_DoesNotCallTodoist()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: false, accountId: "other-account");

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.ApiClient.DidNotReceive().CloseTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TaskErrors.ViewExpired.Message,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_ExpiredView_ReportsExpired()
    {
        var context = new TaskTestContext();

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TaskErrors.ViewExpired.Message,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_RateLimited_ReportsFriendlyMessageAndKeepsTaskActive()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: false);
        context.ApiClient
            .CloseTaskAsync("access", "task-1", Arg.Any<CancellationToken>())
            .Returns(Result.Failure(TodoistErrors.RateLimited));

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            Arg.Is<string>(text => text.Contains("Слишком много запросов")),
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.Items.Single(item => item.TaskId == "task-1").IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task Complete_EditFailure_StillReportsCompletion()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: false);
        context.ApiClient
            .CloseTaskAsync("access", "task-1", Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        context.Sender
            .TryEditTextWithKeyboardAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Failure(new Error("telegram.edit_failed", "Не удалось обновить сообщение.")));

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            CompleteTaskMessages.CompletedFallback,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.Completed,
            Arg.Any<CancellationToken>());
    }

    private static async Task SeedViewAsync(
        TaskTestContext context,
        bool completedFirst,
        string accountId = "todoist-account")
    {
        var items = new[]
        {
            TaskTestContext.Item("task-1", "Первая", isCompleted: completedFirst),
            TaskTestContext.Item("task-2", "Вторая"),
        };
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            accountId,
            TaskTestContext.MessageId,
            0,
            context.TimeProvider.GetUtcNow(),
            items);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);
    }
}
