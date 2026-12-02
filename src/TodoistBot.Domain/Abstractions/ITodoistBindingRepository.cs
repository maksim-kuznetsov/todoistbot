namespace TodoistBot.Domain.Abstractions;

using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Доступ к привязкам Todoist. Пользовательские выборки ограничены
/// <see cref="TelegramUserId"/> (принцип II конституции).
/// </summary>
public interface ITodoistBindingRepository
{
    /// <summary>Найти привязку пользователя по идентификатору Telegram.</summary>
    Task<TodoistBinding?> GetByTelegramUserIdAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Найти привязку по внутреннему идентификатору пользователя.
    /// <para>
    /// Только для внутренних сценариев (OAuth callback), где <paramref name="userId"/> берётся из
    /// доверенного состояния (pending-запрос авторизации), а НЕ из пользовательского ввода:
    /// в отличие от <see cref="GetByTelegramUserIdAsync"/> метод не ограничен tenant-ключом (принцип II).
    /// </para>
    /// </summary>
    Task<TodoistBinding?> GetByUserIdAsync(int userId, CancellationToken cancellationToken);

    /// <summary>Добавить новую привязку (без сохранения).</summary>
    void Add(TodoistBinding binding);

    /// <summary>Удалить привязку (без сохранения).</summary>
    void Remove(TodoistBinding binding);

    /// <summary>Сохранить изменения.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}