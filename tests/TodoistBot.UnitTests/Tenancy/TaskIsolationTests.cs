namespace TodoistBot.UnitTests.Tenancy;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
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

    // ===== Фича 009: навигация и обновление изолированы =====

    [Fact]
    public async Task Page_WithForeignMessageId_RebuildsRequestedMessageOnly()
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

        await context.PageHandler.HandleAsync(
            context.Profile(),
            new TelegramCallback("callback-id", TaskCallbackData.BuildPage(1), 456),
            CancellationToken.None);

        // Чужой снимок (123) не используется: перестраивается именно запрошенное сообщение 456,
        // а снимок 123 остаётся нетронутым.
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            456,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        (await context.ViewStore.GetAsync(
                TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
                123,
                CancellationToken.None))
            .IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Refresh_WithForeignMessageId_RebuildsRequestedMessageOnly()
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

        await context.RefreshHandler.HandleAsync(
            context.Profile(),
            new TelegramCallback("callback-id", TaskCallbackData.Refresh, 456),
            CancellationToken.None);

        // Данные берутся заново для запрошенного сообщения (456), а не из снимка 123.
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            456,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        await context.ApiClient.Received(1).GetActiveTasksAsync("access", Arg.Any<CancellationToken>());
    }

    // ===== Фича 010: очистка /add не трогает чужой список =====

    [Fact]
    public async Task GetLatest_DoesNotReturnAnotherUsersView()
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

        var otherUser = await context.ViewStore.GetLatestAsync(TelegramUserId.From(99), CancellationToken.None);

        otherUser.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task AddRefresher_DoesNotTouchAnotherUsersList()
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

        await context.Refresher.RefreshLatestAsync(TelegramUserId.From(99), CancellationToken.None);

        await context.Sender.DidNotReceive().TryEditRichMessageAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<int>(),
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().GetActiveTasksAsync(
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    // ===== Фича 011: добавление из списка изолировано =====

    [Fact]
    public async Task AddTargetStore_DoesNotReturnAnotherUsersTarget()
    {
        var context = new TaskTestContext();
        await context.AddTargetStore.SetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);

        var otherUser = await context.AddTargetStore.TakeAsync(TelegramUserId.From(99), CancellationToken.None);

        otherUser.Should().BeNull();
    }

    [Fact]
    public async Task AddFromList_DoesNotConsumeAnotherUsersTarget()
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

        // Целевое сообщение принадлежит другому пользователю.
        await context.AddTargetStore.SetAsync(TelegramUserId.From(99), 555, CancellationToken.None);
        context.ApiClient
            .CreateTaskAsync("access", "тест", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-new", "тест")));

        await context.AddFromListService.HandleAsync(
            context.Context("тест", messageId: 1001),
            CancellationToken.None);

        // Чужой target не использован и не потреблён.
        (await context.AddTargetStore.TakeAsync(TelegramUserId.From(99), CancellationToken.None))
            .Should().Be(555);
        // Обновляется собственный последний список пользователя.
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
            Arg.Any<CancellationToken>());
    }
}
