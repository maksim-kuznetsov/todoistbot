namespace TodoistBot.Application.Todoist.Tasks.Add;

/// <summary>Тексты сценария /add.</summary>
public static class AddMessages
{
    public const string ButtonText = "Открыть задачу";
    public const string Empty = "Добавьте текст задачи: /add Купить молоко.";

    public static string BuildCreated(string title, string? url)
    {
        var text = $"Задача создана в Inbox:\n«{title}»";
        return string.IsNullOrWhiteSpace(url)
            ? text + "\n\nСсылка на задачу сейчас недоступна."
            : text + $"\n\nОткрыть задачу: {url}";
    }
}
