namespace TodoistBot.Domain.Enums;

/// <summary>
/// Состояния диалога пользователя (FSM). Хранятся в БД в виде строки.
/// </summary>
public enum DialogState
{
    /// <summary>Диалог не начат / ожидание команды.</summary>
    None = 0,

    /// <summary>Ожидается завершение авторизации Todoist по выданной ссылке.</summary>
    AwaitingTodoistAuthorization = 1,

    /// <summary>Ожидается текст новой задачи (зарезервировано для следующих инкрементов).</summary>
    AwaitingTaskText = 2,

    /// <summary>Ожидается подтверждение отвязки аккаунта Todoist.</summary>
    AwaitingUnlinkConfirmation = 3,
}