namespace TodoistBot.Application.Commands.Unknown;

/// <summary>Ответы на неподдерживаемый ввод.</summary>
public static class UnknownMessages
{
    public const string AvailableCommands =
        "/start, /help, /add, /tasks, /link, /status, /unlink, /cancel";

    public const string UnknownText =
        "Извините, я не понял это сообщение.\n"
        + "Доступные команды: " + AvailableCommands + ".";

    public const string UnsupportedContent =
        "Я умею работать только с текстовыми командами.\n"
        + "Доступные команды: " + AvailableCommands + ".";

    public static string BuildUnknownCommand(string command)
        => $"Команда «{command}» не распознана.\nДоступные команды: {AvailableCommands}.";

    public static string BuildUnknownText()
        => UnknownText;
}