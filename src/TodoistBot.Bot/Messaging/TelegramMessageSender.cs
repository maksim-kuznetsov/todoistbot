namespace TodoistBot.Bot.Messaging;

using Telegram.Bot;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.ValueObjects;

/// <summary>Отправка сообщений через Telegram Bot API.</summary>
public sealed class TelegramMessageSender : ITelegramMessageSender
{
    private readonly ITelegramBotClient _botClient;

    public TelegramMessageSender(ITelegramBotClient botClient)
    {
        _botClient = botClient;
    }

    public async Task SendTextAsync(TelegramUserId telegramUserId, string text, CancellationToken cancellationToken)
    {
        await _botClient
            .SendMessage(chatId: telegramUserId.Value, text: text, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }
}
