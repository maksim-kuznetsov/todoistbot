namespace TodoistBot.Bot.Messaging;

using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>Отправка сообщений через Telegram Bot API.</summary>
public sealed class TelegramMessageSender : ITelegramMessageSender
{
    private readonly ITelegramBotClient _botClient;
    private readonly ILogger<TelegramMessageSender> _logger;

    public TelegramMessageSender(ITelegramBotClient botClient, ILogger<TelegramMessageSender> logger)
    {
        _botClient = botClient;
        _logger = logger;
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
        var keyboard = BuildKeyboard([buttons]);

        await _botClient
            .SendMessage(
                chatId: telegramUserId.Value,
                text: text,
                replyMarkup: keyboard,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<TelegramSentMessage> SendTextWithKeyboardAsync(
        TelegramUserId telegramUserId,
        string text,
        IReadOnlyList<IReadOnlyList<TelegramButton>> buttonRows,
        CancellationToken cancellationToken)
    {
        var keyboard = BuildKeyboard(buttonRows);
        var message = await _botClient
            .SendMessage(
                chatId: telegramUserId.Value,
                text: text,
                replyMarkup: keyboard,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return new TelegramSentMessage(message.MessageId);
    }

    public async Task<Result> TryEditTextWithKeyboardAsync(
        TelegramUserId telegramUserId,
        int messageId,
        string text,
        IReadOnlyList<IReadOnlyList<TelegramButton>> buttonRows,
        CancellationToken cancellationToken)
    {
        try
        {
            await _botClient
                .EditMessageText(
                    chatId: telegramUserId.Value,
                    messageId: messageId,
                    text: text,
                    replyMarkup: BuildKeyboard(buttonRows),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            return Result.Success();
        }
        catch (ApiRequestException ex) when (IsMessageNotModified(ex))
        {
            // Содержимое не изменилось — редактировать нечего; это не ошибка.
            return Result.Success();
        }
        catch (ApiRequestException)
        {
            return Result.Failure(new Error("telegram.edit_failed", TaskMessages.EditFailed));
        }
    }

    public async Task<TelegramSentMessage> SendRichMessageAsync(
        TelegramUserId telegramUserId,
        TelegramRichMessage message,
        TelegramRichFallback fallback,
        CancellationToken cancellationToken)
    {
        try
        {
            var request = new SendRichMessageRequest
            {
                ChatId = telegramUserId.Value,
                RichMessage = new InputRichMessage { Html = RichMessageHtmlBuilder.BuildHtml(message) },
            };

            var sent = await _botClient
                .SendRequest(request, cancellationToken)
                .ConfigureAwait(false);

            return new TelegramSentMessage(sent.MessageId);
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == 400)
        {
            // 400 — клиент не поддерживает насыщенные сообщения: деградация к plain-тексту с
            // клавиатурой. Прочие коды (429/401/403/5xx) не деградируем, а пробрасываем.
            _logger.LogWarning(
                ex,
                "SendRichMessage не удался (код {ErrorCode}): {Description}. Деградация к тексту с клавиатурой.",
                ex.ErrorCode,
                ex.Message);
            return await SendTextWithKeyboardAsync(
                    telegramUserId,
                    fallback.Text,
                    fallback.ButtonRows,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }

    public async Task<Result> TryEditRichMessageAsync(
        TelegramUserId telegramUserId,
        int messageId,
        TelegramRichMessage message,
        TelegramRichFallback fallback,
        CancellationToken cancellationToken)
    {
        try
        {
            var request = new EditMessageTextRequest
            {
                ChatId = telegramUserId.Value,
                MessageId = messageId,
                RichMessage = new InputRichMessage { Html = RichMessageHtmlBuilder.BuildHtml(message) },
                // Явно сбрасываем прежнюю inline-клавиатуру: без reply_markup Telegram оставляет
                // кнопки от прошлого (fallback-)редактирования, и на сообщении появляются
                // «мёртвые» кнопки со stale callback_data.
                ReplyMarkup = new InlineKeyboardMarkup(Array.Empty<InlineKeyboardButton[]>()),
            };

            await _botClient
                .SendRequest(request, cancellationToken)
                .ConfigureAwait(false);

            return Result.Success();
        }
        catch (ApiRequestException ex) when (IsMessageNotModified(ex))
        {
            // Содержимое не изменилось — редактировать нечего; это не ошибка, деградация не нужна.
            return Result.Success();
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == 400)
        {
            // 400 — клиент/сервер не поддержал rich-сообщение. Прочие коды (429/401/403/5xx)
            // не деградируем, а пробрасываем, чтобы не усиливать троттлинг и не терять причину.
            _logger.LogWarning(
                ex,
                "TryEditRichMessage не удался (код {ErrorCode}): {Description}. Деградация к тексту с клавиатурой.",
                ex.ErrorCode,
                ex.Message);
            return await TryEditTextWithKeyboardAsync(
                    telegramUserId,
                    messageId,
                    fallback.Text,
                    fallback.ButtonRows,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Telegram возвращает 400 «message is not modified», если новое содержимое совпадает с текущим.
    /// Это не ошибка: сообщение уже показывает нужное состояние.
    /// </summary>
    private static bool IsMessageNotModified(ApiRequestException exception)
        => exception.ErrorCode == 400
           && exception.Message.Contains("message is not modified", StringComparison.OrdinalIgnoreCase);

    public async Task<Result> TryDeleteMessageAsync(
        TelegramUserId telegramUserId,
        int messageId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _botClient
                .DeleteMessage(
                    chatId: telegramUserId.Value,
                    messageId: messageId,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            return Result.Success();
        }
        catch (ApiRequestException ex)
        {
            // Удаление — best-effort: устаревшее сообщение, отсутствие прав и т.п. не должны
            // ломать основной сценарий, поэтому ошибка возвращается через Result, а не исключением.
            _logger.LogDebug(
                ex,
                "TryDeleteMessage не удался (код {ErrorCode}): {Description}. Удаление пропущено.",
                ex.ErrorCode,
                ex.Message);
            return Result.Failure(new Error("telegram.delete_failed", TaskMessages.DeleteFailed));
        }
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

    private static InlineKeyboardMarkup? BuildKeyboard(
        IReadOnlyList<IReadOnlyList<TelegramButton>> rows)
    {
        if (rows.Count == 0)
        {
            return null;
        }

        var keyboardRows = rows
            .Where(row => row.Count > 0)
            .Select(row => row
                .Select(button => InlineKeyboardButton.WithCallbackData(button.Text, button.CallbackData))
                .ToArray())
            .Where(row => row.Length > 0)
            .ToArray();

        return keyboardRows.Length == 0 ? null : new InlineKeyboardMarkup(keyboardRows);
    }
}
