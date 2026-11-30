namespace TodoistBot.UnitTests.Commands;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Unknown;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

public sealed class UnknownMessageHandlerTests
{
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly UnknownMessageHandler _sut;

    public UnknownMessageHandlerTests()
    {
        _sut = new UnknownMessageHandler(_messageSender, NullLogger<UnknownMessageHandler>.Instance);
    }

    [Fact]
    public void CanHandle_IsCatchAll()
    {
        _sut.CanHandle(CreateContext("/whatever")).Should().BeTrue();
        _sut.CanHandle(CreateContext("текст")).Should().BeTrue();
        _sut.CanHandle(CreateContext(null)).Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_RepliesToUnknownCommand()
    {
        var result = await _sut.HandleAsync(CreateContext("/foo"), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("/foo") && text.Contains("/start")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_RepliesToPlainText()
    {
        await _sut.HandleAsync(CreateContext("просто текст"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains(UnknownMessages.UnknownText)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_RepliesToMissingText()
    {
        await _sut.HandleAsync(CreateContext(null), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains(UnknownMessages.UnsupportedContent)),
            Arg.Any<CancellationToken>());
    }

    private static CommandContext CreateContext(string? text)
        => new(TelegramUserId.From(9), text, new User { Id = 1, TelegramUserId = 9 });
}
