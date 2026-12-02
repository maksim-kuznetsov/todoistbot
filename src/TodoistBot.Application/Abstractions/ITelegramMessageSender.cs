namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Отправка сообщений пользователю. Абстракция над транспортом Telegram.
/// Методы без суффикса <c>Try</c> при сбое транспорта выбрасывают исключение (в отличие от
/// <c>Try*</c>-методов, возвращающих <see cref="Result"/>).
/// </summary>
public interface ITelegramMessageSender
{
    /// <summary>Отправить текст. При сбое транспорта выбрасывает исключение.</summary>
    Task SendTextAsync(TelegramUserId telegramUserId, string text, CancellationToken cancellationToken);

    /// <summary>Отправить текст с URL-кнопкой. При сбое транспорта выбрасывает исключение.</summary>
    Task SendTextWithUrlButtonAsync(
        TelegramUserId telegramUserId,
        string text,
        string buttonText,
        string url,
        CancellationToken cancellationToken);

    /// <summary>Отправить текст с inline-кнопками. При сбое транспорта выбрасывает исключение.</summary>
    Task SendTextWithCallbackButtonsAsync(
        TelegramUserId telegramUserId,
        string text,
        IReadOnlyList<TelegramButton> buttons,
        CancellationToken cancellationToken);

    /// <summary>Отправить сообщение с сеткой inline-кнопок и вернуть идентификатор сообщения.</summary>
    Task<TelegramSentMessage> SendTextWithKeyboardAsync(
        TelegramUserId telegramUserId,
        string text,
        IReadOnlyList<IReadOnlyList<TelegramButton>> buttonRows,
        CancellationToken cancellationToken);

    /// <summary>
    /// Попытаться отредактировать текст и клавиатуру сообщения. Ожидаемая ошибка транспорта
    /// возвращается через <see cref="Result"/>, а не исключением.
    /// </summary>
    Task<Result> TryEditTextWithKeyboardAsync(
        TelegramUserId telegramUserId,
        int messageId,
        string text,
        IReadOnlyList<IReadOnlyList<TelegramButton>> buttonRows,
        CancellationToken cancellationToken);

    /// <summary>
    /// Отправить насыщенное сообщение (интерактивные кнопки внутри текста) и вернуть идентификатор
    /// сообщения. Если транспорт не поддерживает насыщенные сообщения, используется
    /// <paramref name="fallback"/> (plain-текст + inline-клавиатура).
    /// </summary>
    Task<TelegramSentMessage> SendRichMessageAsync(
        TelegramUserId telegramUserId,
        TelegramRichMessage message,
        TelegramRichFallback fallback,
        CancellationToken cancellationToken);

    /// <summary>
    /// Попытаться отредактировать насыщенное сообщение. Ожидаемая ошибка транспорта возвращается
    /// через <see cref="Result"/>, а не исключением; при неподдержке — <paramref name="fallback"/>.
    /// </summary>
    Task<Result> TryEditRichMessageAsync(
        TelegramUserId telegramUserId,
        int messageId,
        TelegramRichMessage message,
        TelegramRichFallback fallback,
        CancellationToken cancellationToken);

    /// <summary>
    /// Попытаться удалить сообщение (best-effort). Ожидаемая ошибка транспорта возвращается
    /// через <see cref="Result"/>, а не исключением; вызывающий обычно игнорирует результат.
    /// </summary>
    Task<Result> TryDeleteMessageAsync(
        TelegramUserId telegramUserId,
        int messageId,
        CancellationToken cancellationToken);

    /// <summary>Ответить на callback-запрос. При сбое транспорта выбрасывает исключение.</summary>
    Task AnswerCallbackAsync(string callbackId, string text, CancellationToken cancellationToken);
}
