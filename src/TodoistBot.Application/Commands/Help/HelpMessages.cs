namespace TodoistBot.Application.Commands.Help;

/// <summary>Текст справки (на русском языке).</summary>
public static class HelpMessages
{
    public static string BuildHelp()
        => "Доступные команды:\n"
         + "/start — начать работу и познакомиться с ботом\n"
         + "/help — показать эту справку\n\n"
         + "Привязка аккаунта Todoist появится в следующих обновлениях.";
}
