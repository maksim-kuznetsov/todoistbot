namespace TodoistBot.Domain.Entities;

using TodoistBot.Domain.Enums;

/// <summary>
/// Привязка аккаунта Todoist к пользователю бота (1:1).
/// Данные авторизации хранятся только в зашифрованном виде.
/// </summary>
public sealed class TodoistBinding
{
    /// <summary>Внутренний идентификатор записи.</summary>
    public int Id { get; set; }

    /// <summary>Владелец привязки (FK на <see cref="User"/>).</summary>
    public int UserId { get; set; }

    /// <summary>Устойчивый идентификатор аккаунта Todoist (не секрет).</summary>
    public string TodoistUserId { get; set; } = string.Empty;

    /// <summary>Отображаемое имя аккаунта Todoist.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Access token, зашифрованный Data Protection.</summary>
    public string AccessTokenProtected { get; set; } = string.Empty;

    /// <summary>Refresh token, зашифрованный Data Protection (актуальная версия после ротации).</summary>
    public string RefreshTokenProtected { get; set; } = string.Empty;

    /// <summary>Момент истечения access token (UTC).</summary>
    public DateTimeOffset AccessTokenExpiresAtUtc { get; set; }

    /// <summary>Фактически выданные scope.</summary>
    public string GrantedScopes { get; set; } = string.Empty;

    /// <summary>Дата текущей успешной привязки (UTC).</summary>
    public DateTimeOffset LinkedAtUtc { get; set; }

    /// <summary>Последняя успешная проверка/использование токена (UTC).</summary>
    public DateTimeOffset LastValidatedAtUtc { get; set; }

    /// <summary>Состояние привязки.</summary>
    public TodoistBindingStatus Status { get; set; } = TodoistBindingStatus.Active;

    /// <summary>SHA-256 токена подтверждения отвязки.</summary>
    public string? UnlinkRequestTokenHash { get; set; }

    /// <summary>Срок действия подтверждения отвязки (UTC).</summary>
    public DateTimeOffset? UnlinkRequestExpiresAtUtc { get; set; }

    /// <summary>Optimistic concurrency token; увеличивается при изменении привязки.</summary>
    public long Version { get; set; }

    /// <summary>Навигация на пользователя.</summary>
    public User User { get; set; } = null!;
}