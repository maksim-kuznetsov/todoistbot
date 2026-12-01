namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;

public sealed class TasksAddCallbackHandlerTests
{
    [Fact]
    public async Task Add_WithActiveBinding_SetsStateAndTargetAndShowsPrompt()
    {
        var context = new TaskTestContext();

        await context.AddCallbackHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Add),
            CancellationToken.None);

        context.User.State.Should().Be(DialogState.AwaitingTaskText);
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            Arg.Is<string>(text => text.Contains("текст задачи") && text.Contains("/cancel")),
            Arg.Any<CancellationToken>());

        var target = await context.AddTargetStore.TakeAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            CancellationToken.None);
        target.Should().Be(TaskTestContext.MessageId);
    }

    [Fact]
    public async Task Add_WithoutBinding_ShowsNotLinkedAndDoesNotActivate()
    {
        var context = new TaskTestContext();
        context.BindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);

        await context.AddCallbackHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Add),
            CancellationToken.None);

        context.User.State.Should().Be(DialogState.None);
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
        var target = await context.AddTargetStore.TakeAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            CancellationToken.None);
        target.Should().BeNull();
    }

    [Fact]
    public async Task Add_WithInvalidBinding_ShowsRelinkAndDoesNotActivate()
    {
        var context = new TaskTestContext(activeBinding: false);

        await context.AddCallbackHandler.HandleAsync(
            context.Profile(),
            context.Callback(TaskCallbackData.Add),
            CancellationToken.None);

        context.User.State.Should().Be(DialogState.None);
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_WithoutMessageId_ShowsViewExpired()
    {
        var context = new TaskTestContext();

        await context.AddCallbackHandler.HandleAsync(
            context.Profile(),
            new TelegramCallback("callback-id", TaskCallbackData.Add, null),
            CancellationToken.None);

        context.User.State.Should().Be(DialogState.None);
        await context.Sender.Received(1).AnswerCallbackAsync(
            "callback-id",
            Arg.Is<string>(text => text.Contains("устарел")),
            Arg.Any<CancellationToken>());
    }
}
