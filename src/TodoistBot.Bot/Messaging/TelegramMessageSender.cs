namespace TodoistBot.Bot.Messaging;

using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;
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

    public async Task SendTextWithUrlButtonAsync(
        TelegramUserId telegramUserId,
        string text,
        string buttonText,
        string url,
        CancellationToken cancellationToken)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithUrl(buttonText, url) },
        });

        await _botClient
            .SendMessage(
                chatId: telegramUserId.Value,
                text: text,
                replyMarkup: keyboard,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task SendTextWithCallbackButtonsAsync(
        TelegramUserId telegramUserId,
        string text,
        IReadOnlyList<TelegramButton> buttons,
        CancellationToken cancellationToken)
    {
        var row = buttons
            .Select(button => InlineKeyboardButton.WithCallbackData(button.Text, button.CallbackData))
            .ToArray();

        var keyboard = new InlineKeyboardMarkup(new[] { row });

        await _botClient
            .SendMessage(
                chatId: telegramUserId.Value,
                text: text,
                replyMarkup: keyboard,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AnswerCallbackAsync(string callbackId, string text, CancellationToken cancellationToken)
    {
        await _botClient
            .AnswerCallbackQuery(
                callbackQueryId: callbackId,
                text: text,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }
}