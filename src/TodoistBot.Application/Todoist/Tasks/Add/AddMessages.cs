namespace TodoistBot.Application.Todoist.Tasks.Add;

using TodoistBot.Application.Todoist.Projects;

/// <summary>Тексты сценария /add. FR-011; contracts. Без секретов.</summary>
public static class AddMessages
{
    public const string ButtonText = "Открыть задачу";
    public const string Empty = "Укажите текст задачи: /add купить молоко.";

    /// <summary>Попап-подсказка при нажатии «➕ Добавить» (фича 011).</summary>
    public const string AddPrompt =
        "Отправьте текст задачи следующим сообщением.\n/cancel — отмена.";

    /// <summary>Отмена режима добавления из списка (фича 011).</summary>
    public const string AddCancelled =
        "Добавление отменено. Список не изменён.";

    /// <summary>Отмена режима добавления другой командой (фича 011).</summary>
    public const string AddCancelledByCommand =
        "Добавление отменено: получена другая команда.";

    /// <summary>Пустой текст задачи в режиме добавления из списка (фича 011).</summary>
    public const string EmptyText =
        "Текст задачи пуст. Отправьте текст задачи или /cancel.";

    /// <summary>Подтверждение создания. MVP3 + FR-011: назвать проект; ссылка/отсутствие ссылки как MVP3.</summary>
    public static string BuildCreated(string title, string? url)
        => BuildCreated(title, url, ProjectMessages.InboxName, isInbox: true);

    public static string BuildCreated(string title, string? url, string projectName, bool isInbox)
    {
        var where = isInbox
            ? "во «Входящих»"
            : $"в проекте «{ProjectMessages.Escape(projectName)}»";
        var text = $"Задача создана {where}:\n«{ProjectMessages.Escape(title)}»";
        return string.IsNullOrWhiteSpace(url)
            ? text + "\n\nСсылка на задачу сейчас недоступна."
            : text + $"\n\nОткрыть задачу: {url}";
    }
}
