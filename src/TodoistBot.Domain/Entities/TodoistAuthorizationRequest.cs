namespace TodoistBot.Domain.Entities;

/// <summary>
/// Одноразовый запрос авторизации Todoist. Хранит только SHA-256 от state.
/// Не более одного активного запроса на пользователя.
/// </summary>
public sealed class TodoistAuthorizationRequest
{
    /// <summary>Внутренний идентификатор записи.</summary>
    public int Id { get; set; }

    /// <summary>Пользователь, запросивший привязку (FK на <see cref="User"/>).</summary>
    public int UserId { get; set; }

    /// <summary>SHA-256 от одноразового state (hex).</summary>
    public string StateHash { get; set; } = string.Empty;

    /// <summary>Момент выдачи ссылки (UTC).</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Момент истечения ссылки (UTC).</summary>
    public DateTimeOffset ExpiresAtUtc { get; set; }

    /// <summary>Навигация на пользователя.</summary>
    public User User { get; set; } = null!;
}