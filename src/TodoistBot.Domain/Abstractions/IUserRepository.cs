namespace TodoistBot.Domain.Abstractions;

using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Доступ к пользователям. Все операции обязаны быть ограничены рамками
/// <see cref="TelegramUserId"/> (принцип II конституции).
/// </summary>
public interface IUserRepository
{
    /// <summary>Найти пользователя по идентификатору Telegram.</summary>
    Task<User?> GetByTelegramUserIdAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken);

    /// <summary>Добавить нового пользователя в хранилище (без сохранения).</summary>
    void Add(User user);

    /// <summary>Сохранить изменения в хранилище.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
