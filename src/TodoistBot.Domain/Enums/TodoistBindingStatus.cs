namespace TodoistBot.Domain.Enums;

/// <summary>Состояние привязки аккаунта Todoist.</summary>
public enum TodoistBindingStatus
{
    /// <summary>Привязка действует: токены можно использовать и продлевать.</summary>
    Active = 0,

    /// <summary>Доступ отклонён или не может быть продлён; требуется повторная привязка.</summary>
    Invalid = 1,
}