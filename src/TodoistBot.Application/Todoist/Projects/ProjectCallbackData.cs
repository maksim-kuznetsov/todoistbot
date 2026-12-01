namespace TodoistBot.Application.Todoist.Projects;

/// <summary>
/// Разбор и сборка callback-данных выбора проекта. Префикс <c>td:project:</c>.
/// Telegram callback ≤64 байт; без токенов/секретов/содержимого задач; <c>projectId</c> не секрет,
/// но перепроверяется при обработке. contracts/project-selection.md.
/// </summary>
public static class ProjectCallbackData
{
    public const string Prefix = "td:project:";
    public const string Inbox = Prefix + "inbox";
    public const string Reset = Prefix + "reset";
    public const string Noop = Prefix + "noop";
    public const string Close = Prefix + "close";

    private const string SelectPrefix = Prefix + "select:";
    private const string PagePrefix = Prefix + "page:";
    private const int MaxProjectIdLength = 40;
    private const int MaxCallbackLength = 64;

    /// <summary>Callback фичи выбора проекта.</summary>
    public static bool IsProject(string? data)
        => !string.IsNullOrEmpty(data) && data.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Выбрать проект: <c>td:project:select:&lt;projectId&gt;</c>.</summary>
    public static string BuildSelect(string projectId)
    {
        if (!IsValidProjectId(projectId))
        {
            throw new ArgumentException("Некорректный идентификатор проекта.", nameof(projectId));
        }

        return SelectPrefix + projectId;
    }

    public static bool TryParseSelect(string data, out string projectId)
    {
        projectId = string.Empty;
        if (string.IsNullOrEmpty(data)
            || !data.StartsWith(SelectPrefix, StringComparison.Ordinal)
            || data.Length > MaxCallbackLength
            || data.Length <= SelectPrefix.Length)
        {
            return false;
        }

        var candidate = data[SelectPrefix.Length..];
        if (!IsValidProjectId(candidate))
        {
            return false;
        }

        projectId = candidate;
        return true;
    }

    /// <summary>Страница: <c>td:project:page:&lt;N&gt;</c>, N ≥ 1.</summary>
    public static string BuildPage(int page)
    {
        if (page < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(page));
        }

        return PagePrefix + page.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static bool TryParsePage(string data, out int page)
    {
        page = 0;
        if (string.IsNullOrEmpty(data)
            || !data.StartsWith(PagePrefix, StringComparison.Ordinal)
            || data.Length > MaxCallbackLength
            || data.Length <= PagePrefix.Length)
        {
            return false;
        }

        var candidate = data[PagePrefix.Length..];
        if (!int.TryParse(
                candidate,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var value)
            || value < 1)
        {
            return false;
        }

        page = value;
        return true;
    }

    /// <summary>id проекта Todoist: непустой, ≤40, ASCII буквы/цифры/<c>_</c>/<c>-</c>. Не секрет.</summary>
    public static bool IsValidProjectId(string? projectId)
        => !string.IsNullOrWhiteSpace(projectId)
           && projectId.Length <= MaxProjectIdLength
           && projectId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}
