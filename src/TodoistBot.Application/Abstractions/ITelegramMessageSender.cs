namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Отправка сообщений пользователю. Абстракция над транспортом Telegram.
/// </summary>
public interface ITelegramMessageSender
{
    Task SendTextAsync(TelegramUserId telegramUserId, string text, CancellationToken cancellationToken);

    Task SendTextWithUrlButtonAsync(
        TelegramUserId telegramUserId,
        string text,
        string buttonText,
        string url,
        CancellationToken cancellationToken);

    Task SendTextWithCallbackButtonsAsync(
        TelegramUserId telegramUserId,
        string text,
        IReadOnlyList<TelegramButton> buttons,
        CancellationToken cancellationToken);

    Task AnswerCallbackAsync(string callbackId, string text, CancellationToken cancellationToken);
}