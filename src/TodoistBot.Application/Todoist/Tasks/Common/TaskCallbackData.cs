namespace TodoistBot.Application.Todoist.Tasks.Common;

using System.Globalization;

/// <summary>Разбор и сборка callback-данных задач. Данные не содержат содержимого задач и секретов.</summary>
public static class TaskCallbackData
{
    public const string More = "td:tasks:more";
    public const string Refresh = "td:tasks:refresh";
    public const string Add = "td:tasks:add";
    public const string Prefix = "td:tasks:";
    private const string DonePrefix = "td:tasks:done:";
    private const string ReopenPrefix = "td:tasks:reopen:";
    private const string PagePrefix = "td:tasks:page:";
    private const int MaxTaskIdLength = 40;
    private const int MaxCallbackLength = 64;

    /// <summary>Callback завершения задачи (чекбокс ⬜).</summary>
    public static string BuildDone(string taskId) => Build(DonePrefix, taskId);

    /// <summary>Callback возврата задачи в активные (чекбокс ☑️).</summary>
    public static string BuildReopen(string taskId) => Build(ReopenPrefix, taskId);

    /// <summary>Callback перехода на абсолютную страницу <paramref name="pageIndex"/> (0-based).</summary>
    public static string BuildPage(int pageIndex)
    {
        if (pageIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        return PagePrefix + pageIndex.ToString(CultureInfo.InvariantCulture);
    }

    public static bool IsTaskCallback(string data)
        => data.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool IsMore(string data)
        => string.Equals(data, More, StringComparison.Ordinal);

    /// <summary>Callback обновления списка на месте.</summary>
    public static bool IsRefresh(string data)
        => string.Equals(data, Refresh, StringComparison.Ordinal);

    /// <summary>Callback кнопки «➕ Добавить» (добавление задачи из списка).</summary>
    public static bool IsAdd(string data)
        => string.Equals(data, Add, StringComparison.Ordinal);

    public static bool TryParseDone(string data, out string taskId)
        => TryParse(data, DonePrefix, out taskId);

    public static bool TryParseReopen(string data, out string taskId)
        => TryParse(data, ReopenPrefix, out taskId);

    /// <summary>Разбор callback перехода на страницу: <c>td:tasks:page:&lt;N&gt;</c>, N ≥ 0.</summary>
    public static bool TryParsePage(string data, out int pageIndex)
        => TryParsePage(data, PagePrefix, out pageIndex);

    /// <summary>Является ли callback переходом на страницу.</summary>
    public static bool IsPage(string data)
        => TryParsePage(data, out _);

    private static string Build(string prefix, string taskId)
    {
        if (!IsValidTaskId(taskId))
        {
            throw new ArgumentException("Некорректный идентификатор задачи.", nameof(taskId));
        }

        return prefix + taskId;
    }

    private static bool TryParse(string data, string prefix, out string taskId)
    {
        taskId = string.Empty;
        if (!data.StartsWith(prefix, StringComparison.Ordinal)
            || data.Length > MaxCallbackLength
            || data.Length <= prefix.Length)
        {
            return false;
        }

        var candidate = data[prefix.Length..];
        if (!IsValidTaskId(candidate))
        {
            return false;
        }

        taskId = candidate;
        return true;
    }

    private static bool TryParsePage(string data, string prefix, out int pageIndex)
    {
        pageIndex = 0;
        if (string.IsNullOrEmpty(data)
            || !data.StartsWith(prefix, StringComparison.Ordinal)
            || data.Length > MaxCallbackLength
            || data.Length <= prefix.Length)
        {
            return false;
        }

        var candidate = data[prefix.Length..];
        if (!int.TryParse(candidate, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value < 0)
        {
            return false;
        }

        pageIndex = value;
        return true;
    }

    private static bool IsValidTaskId(string taskId)
        => taskId.Length is > 0 and <= MaxTaskIdLength
           && taskId.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');
}
