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
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Is<TelegramRichMessage>(message => Flatten(message).Contains("Первая")),
            Arg.Any<TelegramRichFallback>(),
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
    public async Task Complete_ExpiredView_CompletesTaskAndRebuildsList()
    {
        var context = new TaskTestContext();

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.ApiClient.Received(1).CloseTaskAsync("access", "task-1", Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.Completed,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).TryEditRichMessageAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            Arg.Any<TelegramRichMessage>(),
            Arg.Any<TelegramRichFallback>(),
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
            .TryEditRichMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<TelegramRichMessage>(),
                Arg.Any<TelegramRichFallback>(),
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

    // Фича 005: завершение сохраняет поля фильтра в снимке и не ограничивается выбранным проектом.
    [Fact]
    public async Task Complete_PreservesProjectFilterFields_InSavedView()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "work";
        var items = new[] { TaskTestContext.Item("task-1", "Первая"), TaskTestContext.Item("task-2", "Вторая") };
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            0,
            context.TimeProvider.GetUtcNow(),
            items,
            "work",
            "Работа",
            false);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);
        context.ApiClient.CloseTaskAsync("access", "task-1", Arg.Any<CancellationToken>()).Returns(Result.Success());

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        var saved = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        saved.IsSuccess.Should().BeTrue();
        saved.Value.ProjectFilterId.Should().Be("work");
        saved.Value.ProjectName.Should().Be("Работа");
        saved.Value.IsInbox.Should().BeFalse();
        saved.Value.Items.Single(i => i.TaskId == "task-1").IsCompleted.Should().BeTrue();
        // завершение не меняет выбор проекта
        context.User.SelectedProjectId.Should().Be("work");
    }

    [Fact]
    public async Task Reopen_Success_ReopensUpdatesViewAndMessage()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: true);
        context.ApiClient
            .ReopenTaskAsync("access", "task-1", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildReopen("task-1")),
            CancellationToken.None);

        await context.ApiClient.Received(1).ReopenTaskAsync("access", "task-1", Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CloseTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.Reopened,
            Arg.Any<CancellationToken>());

        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.Items.Single(item => item.TaskId == "task-1").IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task Reopen_AlreadyActive_DoesNotCallTodoist()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: false);

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildReopen("task-1")),
            CancellationToken.None);

        await context.ApiClient.DidNotReceive().ReopenTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.AlreadyActive,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reopen_Todoist404_KeepsCompletedAndReportsMissing()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: true);
        context.ApiClient
            .ReopenTaskAsync("access", "task-1", Arg.Any<CancellationToken>())
            .Returns(Result.Failure(TaskErrors.TaskNotFound));

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildReopen("task-1")),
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
    public async Task Reopen_RateLimited_ReportsFriendlyMessageAndKeepsCompleted()
    {
        var context = new TaskTestContext();
        await SeedViewAsync(context, completedFirst: true);
        context.ApiClient
            .ReopenTaskAsync("access", "task-1", Arg.Any<CancellationToken>())
            .Returns(Result.Failure(TodoistErrors.RateLimited));

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildReopen("task-1")),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            Arg.Is<string>(text => text.Contains("Слишком много запросов")),
            Arg.Any<CancellationToken>());
        var view = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        view.Value.Items.Single(item => item.TaskId == "task-1").IsCompleted.Should().BeTrue();
    }

    // ===== Фича 008: действия в дереве (задача любого уровня) =====

    [Fact]
    public async Task Complete_NestedSubtask_ClosesOnlyThatTaskAndPreservesDepth()
    {
        var context = new TaskTestContext();
        var items = new[]
        {
            TaskTestContext.Item("parent", "Родитель"),
            TaskTestContext.Item("child", "Подзадача", depth: 1),
        };
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            0,
            context.TimeProvider.GetUtcNow(),
            items);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);
        context.ApiClient.CloseTaskAsync("access", "child", Arg.Any<CancellationToken>()).Returns(Result.Success());

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("child")),
            CancellationToken.None);

        await context.ApiClient.Received(1).CloseTaskAsync("access", "child", Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CloseTaskAsync("access", "parent", Arg.Any<CancellationToken>());
        var saved = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        var child = saved.Value.Items.Single(item => item.TaskId == "child");
        child.IsCompleted.Should().BeTrue();
        child.Depth.Should().Be(1);
        saved.Value.Items.Single(item => item.TaskId == "parent").IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task Complete_ParentWithActiveChildren_KeepsChildrenInView()
    {
        var context = new TaskTestContext();
        var items = new[]
        {
            TaskTestContext.Item("parent", "Родитель"),
            TaskTestContext.Item("child", "Подзадача", depth: 1),
        };
        var view = new TaskListView(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            0,
            context.TimeProvider.GetUtcNow(),
            items);
        await context.ViewStore.SaveAsync(view, CancellationToken.None);
        context.ApiClient.CloseTaskAsync("access", "parent", Arg.Any<CancellationToken>()).Returns(Result.Success());

        await context.CompleteHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("parent")),
            CancellationToken.None);

        var saved = await context.ViewStore.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);
        saved.Value.Items.Should().HaveCount(2);
        saved.Value.Items.Single(item => item.TaskId == "parent").IsCompleted.Should().BeTrue();
        var child = saved.Value.Items.Single(item => item.TaskId == "child");
        child.IsCompleted.Should().BeFalse();
        child.Depth.Should().Be(1);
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

    private static string Flatten(TelegramRichMessage message)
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
                }
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }
}
