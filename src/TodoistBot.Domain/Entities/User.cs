namespace TodoistBot.Domain.Entities;

using TodoistBot.Domain.Enums;

/// <summary>
/// Пользователь бота. Одна запись на одного пользователя Telegram.
/// </summary>
public sealed class User
{
    /// <summary>Внутренний идентификатор записи.</summary>
    public int Id { get; set; }

    /// <summary>Идентификатор пользователя в Telegram (уникальный).</summary>
    public long TelegramUserId { get; set; }

    /// <summary>Telegram-username (может отсутствовать).</summary>
    public string? Username { get; set; }

    /// <summary>Имя пользователя из Telegram (может отсутствовать).</summary>
    public string? FirstName { get; set; }

    /// <summary>Момент первой регистрации в UTC.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Текущий шаг диалога (FSM). По умолчанию — <see cref="DialogState.None"/>.</summary>
    public DialogState State { get; set; } = DialogState.None;
}
