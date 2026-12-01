namespace TodoistBot.UnitTests.Tenancy;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.Tasks;

public sealed class TaskIsolationTests
{
    [Fact]
    public async Task ViewStore_DoesNotReturnAnotherUsersView()
    {
        var context = new TaskTestContext();
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            0,
            context.TimeProvider.GetUtcNow(),
            [TaskTestContext.Item("task-1")]);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);

        var otherUser = await context.ViewStore.GetAsync(
            TelegramUserId.From(99),
            TaskTestContext.MessageId,
            CancellationToken.None);

        otherUser.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Complete_WithForeignTaskId_DoesNotCallTodoist()
    {
        var context = new TaskTestContext();
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            0,
            context.TimeProvider.GetUtcNow(),
            [TaskTestContext.Item("own-task")]);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);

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
    public async Task Complete_WithDifferentMessageId_DoesNotUseAnotherMessagesView()
    {
        var context = new TaskTestContext();
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            123,
            0,
            context.TimeProvider.GetUtcNow(),
            [TaskTestContext.Item("own-task")]);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);

        var otherMessage = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            456,
            CancellationToken.None);

        otherMessage.IsFailure.Should().BeTrue();
    }
}
