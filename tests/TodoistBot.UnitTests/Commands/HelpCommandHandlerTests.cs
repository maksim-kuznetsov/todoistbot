namespace TodoistBot.UnitTests.Commands;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Help;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

public sealed class HelpCommandHandlerTests
{
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly HelpCommandHandler _sut;

    public HelpCommandHandlerTests()
    {
        _sut = new HelpCommandHandler(_messageSender, NullLogger<HelpCommandHandler>.Instance);
    }

    [Fact]
    public void CanHandle_RecognizesHelpCommand()
    {
        _sut.CanHandle(CreateContext("/help")).Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_ListsAvailableCommands()
    {
        var result = await _sut.HandleAsync(CreateContext("/help"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("/start") && text.Contains("/help")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_TasksHelpMentionsEmojiPriorityAndInlineComplete()
    {
        await _sut.HandleAsync(CreateContext("/help"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("приоритет-эмодзи") && text.Contains("✅") && text.Contains("новые выше")),
            Arg.Any<CancellationToken>());
    }

    private static CommandContext CreateContext(string text)
        => new(TelegramUserId.From(7), text, new User { Id = 1, TelegramUserId = 7 });
}
