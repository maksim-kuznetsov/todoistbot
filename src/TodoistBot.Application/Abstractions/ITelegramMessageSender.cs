namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Отправка текстовых сообщений пользователю. Абстракция над транспортом Telegram.
/// </summary>
public interface ITelegramMessageSender
{
    Task SendTextAsync(TelegramUserId telegramUserId, string text, CancellationToken cancellationToken);
}
