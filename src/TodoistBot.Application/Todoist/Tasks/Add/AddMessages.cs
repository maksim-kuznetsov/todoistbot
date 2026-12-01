namespace TodoistBot.Application.Todoist.Tasks.Add;

using TodoistBot.Application.Todoist.Projects;

/// <summary>Тексты сценария /add. FR-011; contracts. Без секретов.</summary>
public static class AddMessages
{
    public const string ButtonText = "Открыть задачу";
    public const string Empty = "Укажите текст задачи: /add купить молоко.";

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
