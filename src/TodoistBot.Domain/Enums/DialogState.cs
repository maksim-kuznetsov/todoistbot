namespace TodoistBot.Domain.Enums;

/// <summary>
/// Состояния диалога пользователя (FSM). Хранятся в БД в виде строки.
/// </summary>
public enum DialogState
{
    /// <summary>Диалог не начат / ожидание команды.</summary>
    None = 0,

    /// <summary>Ожидается ввод API-токена Todoist (зарезервировано для следующих инкрементов).</summary>
    AwaitingTodoistToken = 1,

    /// <summary>Ожидается текст новой задачи (зарезервировано для следующих инкрементов).</summary>
    AwaitingTaskText = 2,
}
