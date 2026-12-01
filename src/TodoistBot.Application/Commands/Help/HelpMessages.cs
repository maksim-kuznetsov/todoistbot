namespace TodoistBot.Application.Commands.Help;

/// <summary>Текст справки (на русском языке).</summary>
public static class HelpMessages
{
    public static string BuildHelp()
        => "Доступные команды:\n"
         + "/start — начать работу\n"
         + "/help — показать эту справку\n"
         + "/add <текст> — создать задачу в выбранном проекте (по умолчанию «Входящие»)\n"
         + "/project — выбрать проект Todoist, в который добавляются новые задачи (по умолчанию «Входящие»; требуется привязка /link)\n"
         + "/tasks — показать активные задачи\n"
         + "/link — привязать аккаунт Todoist\n"
         + "/status — состояние привязки\n"
         + "/unlink — отвязать аккаунт Todoist\n"
         + "/cancel — отменить текущее действие";
}
