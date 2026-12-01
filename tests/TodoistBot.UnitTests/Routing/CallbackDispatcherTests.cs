namespace TodoistBot.UnitTests.Routing;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.Complete;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.Tasks;

public sealed class CallbackDispatcherTests
{
    [Fact]
    public async Task Dispatch_TasksMore_IsRoutedToTaskHandler()
    {
        var context = new TaskTestContext();
        var dispatcher = CreateDispatcher(context);

        await dispatcher.DispatchAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.More),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            TasksMessages.Refreshed,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dispatch_TasksDone_IsRoutedToCompletionHandler()
    {
        var context = new TaskTestContext();
        var dispatcher = CreateDispatcher(context);

        await dispatcher.DispatchAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildDone("task-1")),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.Completed,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dispatch_TasksReopen_IsRoutedToCompletionHandler()
    {
        var context = new TaskTestContext();
        var dispatcher = CreateDispatcher(context);

        await dispatcher.DispatchAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.BuildReopen("task-1")),
            CancellationToken.None);

        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            CompleteTaskMessages.Reopened,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Dispatch_UnknownCallback_ShowsSupportedCommands()
    {
        var context = new TaskTestContext();
        var dispatcher = CreateDispatcher(context);

        var result = await dispatcher.DispatchAsync(
            context.Profile(),
            context.Callback("td:unknown"),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            "Кнопка не поддерживается.",
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("/add") && text.Contains("/tasks")),
            Arg.Any<CancellationToken>());
    }

    private static CallbackDispatcher CreateDispatcher(TaskTestContext context)
    {
        var unlinkHandler = new UnlinkCallbackHandler(
            context.BindingRepository,
            context.OAuthClient,
            context.TokenProtector,
            context.Sender,
            context.TimeProvider,
            NullLogger<UnlinkCallbackHandler>.Instance);

        var projectSelectionHandler = new ProjectSelectionCallbackHandler(
            context.ProjectSelection,
            context.Sender,
            NullLogger<ProjectSelectionCallbackHandler>.Instance);

        return new CallbackDispatcher(
            context.Sender,
            unlinkHandler,
            context.PageHandler,
            context.RefreshHandler,
            context.AddCallbackHandler,
            context.CompleteHandler,
            projectSelectionHandler,
            NullLogger<CallbackDispatcher>.Instance);
    }
}
