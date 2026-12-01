namespace TodoistBot.Application.Routing;

/// <summary>Поддерживаемые команды бота.</summary>
public static class BotCommands
{
    public const string Start = "/start";
    public const string Help = "/help";
    public const string Link = "/link";
    public const string Status = "/status";
    public const string Unlink = "/unlink";
    public const string Cancel = "/cancel";
    public const string Add = "/add";
    public const string Tasks = "/tasks";

    /// <summary>Выбор проекта Todoist, в который добавляются новые задачи. data-model.md / contracts.</summary>
    public const string Project = "/project";
}