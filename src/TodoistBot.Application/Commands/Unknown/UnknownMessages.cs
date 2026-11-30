namespace TodoistBot.Application.Commands.Unknown;

/// <summary>Тексты ответов на неподдерживаемый ввод (на русском языке).</summary>
public static class UnknownMessages
{
    public const string AvailableCommands = "Доступные команды: /start, /help.";

    public const string UnknownText =
        "Извините, я не понял это сообщение.\n" + AvailableCommands;

    public const string UnsupportedContent =
        "Пока я умею работать только с текстом.\n" + AvailableCommands;

    public static string BuildUnknownCommand(string command)
        => $"Команда «{command}» не распознана.\n" + AvailableCommands;
}
