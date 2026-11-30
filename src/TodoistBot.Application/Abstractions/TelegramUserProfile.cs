namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Профиль пользователя, извлечённый из входящего обновления Telegram.
/// Транспортно-независимое представление: слой Application не знает о типах Telegram.Bot.
/// </summary>
public sealed record TelegramUserProfile(
    TelegramUserId TelegramUserId,
    string? Username,
    string? FirstName);
