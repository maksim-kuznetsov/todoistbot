namespace TodoistBot.UnitTests.Bot;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using TodoistBot.Application.Abstractions;
using TodoistBot.Bot.Messaging;
using TodoistBot.Domain.ValueObjects;

public sealed class TelegramMessageSenderTests
{
    private readonly ITelegramBotClient _botClient = Substitute.For<ITelegramBotClient>();
    private readonly TelegramMessageSender _sut;

    public TelegramMessageSenderTests()
    {
        _sut = new TelegramMessageSender(_botClient, NullLogger<TelegramMessageSender>.Instance);
    }

    [Fact]
    public async Task TryEditRichMessage_MessageNotModified_IsSuccessWithoutKeyboardFallback()
    {
        // Telegram отвечает 400 «message is not modified», если содержимое совпало с текущим.
        // Это не ошибка и не повод превращать список в инлайн-клавиатуру.
        _botClient
            .SendRequest(Arg.Any<IRequest<Message>>(), Arg.Any<CancellationToken>())
            .Returns<Task<Message>>(_ => throw new ApiRequestException("Bad Request: message is not modified", 400));

        var result = await _sut.TryEditRichMessageAsync(
            TelegramUserId.From(1),
            10,
            new TelegramRichMessage([], []),
            new TelegramRichFallback("текст", []),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _botClient.Received(1).SendRequest(Arg.Any<IRequest<Message>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TryEditRichMessage_OtherApiError_FallsBackToKeyboardEdit()
    {
        var attempts = 0;
        _botClient
            .SendRequest(Arg.Any<IRequest<Message>>(), Arg.Any<CancellationToken>())
            .Returns<Task<Message>>(_ =>
            {
                attempts++;
                return attempts == 1
                    ? throw new ApiRequestException("Bad Request: can't parse rich message", 400)
                    : Task.FromResult(new Message());
            });

        var result = await _sut.TryEditRichMessageAsync(
            TelegramUserId.From(1),
            10,
            new TelegramRichMessage([], []),
            new TelegramRichFallback("текст", []),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        attempts.Should().Be(2);
    }
}
