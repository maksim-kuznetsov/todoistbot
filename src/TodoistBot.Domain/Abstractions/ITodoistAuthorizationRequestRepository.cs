namespace TodoistBot.Domain.Abstractions;

using TodoistBot.Domain.Entities;

/// <summary>
/// Доступ к одноразовым запросам авторизации Todoist.
/// </summary>
public interface ITodoistAuthorizationRequestRepository
{
    /// <summary>Найти запрос по SHA-256 от state (включая пользователя).</summary>
    Task<TodoistAuthorizationRequest?> GetByStateHashAsync(string stateHash, CancellationToken cancellationToken);

    /// <summary>
    /// Заменить активный запрос пользователя новым (без сохранения; удаление и вставка
    /// сохраняются одним <c>SaveChanges</c> вызывающего кода — атомарно).
    /// </summary>
    Task ReplaceForUserAsync(
        int userId,
        string stateHash,
        DateTimeOffset createdAtUtc,
        DateTimeOffset expiresAtUtc,
        CancellationToken cancellationToken);

    /// <summary>Атомарно потребить запрос. Возвращает <c>true</c>, если удалена ровно одна строка.</summary>
    Task<bool> TryConsumeAsync(string stateHash, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    /// <summary>Удалить активный запрос пользователя.</summary>
    Task DeleteForUserAsync(int userId, CancellationToken cancellationToken);

    /// <summary>Удалить все просроченные запросы. Возвращает количество удалённых.</summary>
    Task<int> DeleteExpiredAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken);
}