namespace TodoistBot.Application.Commands.Unknown;

/// <summary>Ответы на неподдерживаемый ввод.</summary>
public static class UnknownMessages
{
    public const string AvailableCommands =
        "/start, /help, /add, /project, /tasks, /link, /status, /unlink, /cancel";

    public const string UnsupportedButton = "Кнопка не поддерживается.";

    public const string UnknownText =
        "Извините, я не понял это сообщение.\n"
        + "Доступные команды: " + AvailableCommands + ".";

    public const string UnsupportedContent =
        "Я умею работать только с текстовыми командами.\n"
        + "Доступные команды: " + AvailableCommands + ".";

    // Ограничение эха ввода: пользователь может прислать «/» + тысячи символов, и итоговый
    // текст превысил бы лимит Telegram (4096), из-за чего отправка упала бы исключением (FR-007).
    private const int MaxEchoedCommandLength = 64;

    public static string BuildUnknownCommand(string command)
    {
        var safeCommand = command.Length > MaxEchoedCommandLength
            ? string.Concat(command.AsSpan(0, MaxEchoedCommandLength), "…")
            : command;

        return $"Команда «{safeCommand}» не распознана.\nДоступные команды: {AvailableCommands}.";
    }
}