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
        await SeedViewAsync(context, 25, pageIndex: 0);

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<TelegramRichMessage>(message => Flatten(message).Contains("Показаны 21–25") && Flatten(message).Contains("Задача 21")),
            Arg.Any<TelegramRichFallback>(),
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
        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task More_WithExpiredView_RebuildsListInPlace()
    {
        var context = new TaskTestContext();

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TasksMessages.Refreshed,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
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
        await SeedViewAsync(context, 25, pageIndex: 0);
        context.Sender
            .TryEditRichMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<TelegramRichMessage>(),
                Arg.Any<TelegramRichFallback>(),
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

    // ===== Фича 009: навигация по абсолютной странице =====

    [Fact]
    public async Task Page_Forward_ShowsNextPageAndSavesIndex()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 25, pageIndex: 0);

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildPage(1)),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<TelegramRichMessage>(message => Flatten(message).Contains("Показаны 21–25") && Flatten(message).Contains("Задача 21")),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.PageIndex.Should().Be(1);
    }

    [Fact]
    public async Task Page_Back_ShowsPreviousPage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 25, pageIndex: 1);

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildPage(0)),
            CancellationToken.None);

        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<TelegramRichMessage>(message => Flatten(message).Contains("Показаны 1–20")),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.PageIndex.Should().Be(0);
    }

    [Fact]
    public async Task Page_BeyondLastPage_ReportsLastPageWithoutEdit()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 25, pageIndex: 1);

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildPage(5)),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync("callback-id", TasksMessages.LastPage, Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Page_DuplicateSamePage_ReportsPageUpdatedWithoutEdit()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 25, pageIndex: 0);

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildPage(0)),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync("callback-id", TasksMessages.PageUpdated, Arg.Any<CancellationToken>());
        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Page_WithExpiredView_RebuildsListInPlace()
    {
        var context = new TaskTestContext();

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildPage(1)),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TasksMessages.Refreshed,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Page_AfterAccountChange_ReportsExpiredAndRemovesView()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 25, pageIndex: 0, accountId: "other-account");

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildPage(1)),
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
    public async Task Page_WhenEditFails_ReportsFailureAndKeepsPage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, 25, pageIndex: 0);
        context.Sender
            .TryEditRichMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<TelegramRichMessage>(),
                Arg.Any<TelegramRichFallback>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Failure(new Error("telegram.edit_failed", "Не удалось обновить сообщение.")));

        await context.PageHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildPage(1)),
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

    private static string Flatten(TelegramRichMessage message)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var paragraph in message.Paragraphs)
        {
            foreach (var inline in paragraph.Inlines)
            {
                if (inline is TelegramRichText text)
                {
                    builder.Append(text.Text);
                }
                else if (inline is TelegramRichBold bold)
                {
                    builder.Append(bold.Text);
                }
                else if (inline is TelegramRichMuted muted)
                {
                    builder.Append(muted.Text);
                }
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }
}
