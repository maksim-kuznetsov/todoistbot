namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class TasksPageCallbackHandlerTests
{
    [Fact]
    public async Task More_ShowsNextPageAndSavesIndex()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 12, pageIndex: 0);

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditTextWithKeyboardAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<string>(text => text.Contains("Показаны 11–12") && text.Contains("11. Задача 11")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.PageIndex.Should().Be(1);
    }

    [Fact]
    public async Task More_OnLastPage_ReportsLastPage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 5, pageIndex: 0);

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TasksMessages.LastPage,
            Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryEditTextWithKeyboardAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task More_WithExpiredView_ReportsExpired()
    {
        var context = new TaskTestContext();

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TaskErrors.ViewExpired.Message,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task More_AfterAccountChange_ReportsExpiredAndRemovesView()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 12, pageIndex: 0, accountId: "other-account");

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TaskErrors.ViewExpired.Message,
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task More_WhenEditFails_ReportsFailureAndKeepsPage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 12, pageIndex: 0);
        context.Sender
            .TryEditTextWithKeyboardAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Failure(new Error("telegram.edit_failed", "Не удалось обновить сообщение.")));

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TasksMessages.PageFailed,
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.PageIndex.Should().Be(0);
    }

    private static async Task SeedViewAsync(
        TaskTestContext context,
        int count,
        int pageIndex,
        string accountId = "todoist-account")
    {
        var items = Enumerable.Range(1, count)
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
}
