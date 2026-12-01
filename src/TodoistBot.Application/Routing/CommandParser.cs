using System.Globalization;

namespace TodoistBot.Application.Routing;

/// <summary>
/// Разбор текста сообщения на команду и аргументы.
/// </summary>
public static class CommandParser
{
    /// <summary>
    /// Извлечь команду (первый токен, приведённый к нижнему регистру, без суффикса @botname).
    /// Возвращает <c>null</c>, если сообщение не является командой.
    /// </summary>
    public static string? ExtractCommand(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        ReadOnlySpan<char> span = text.TrimStart();
        if (span.Length == 0 || span[0] != '/')
        {
            return null;
        }

        var length = span.IndexOfAny(" \t\r\n".AsSpan());
        var command = length < 0 ? span : span[..length];

        var atIndex = command.IndexOf('@');
        if (atIndex >= 0)
        {
            command = command[..atIndex];
        }

        return command.ToString().ToLower(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Извлечь текст после команды (включая @botname), сохранив внутренние пробелы
    /// и переводы строк. Ведущие и завершающие пробелы обрезаются.
    /// </summary>
    public static string ExtractArguments(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        ReadOnlySpan<char> span = text.TrimStart();
        if (span.Length == 0 || span[0] != '/')
        {
            return string.Empty;
        }

        var length = span.IndexOfAny(" \t\r\n".AsSpan());
        if (length < 0 || length >= span.Length - 1)
        {
            return string.Empty;
        }

        return span[(length + 1)..].Trim().ToString();
    }
}
