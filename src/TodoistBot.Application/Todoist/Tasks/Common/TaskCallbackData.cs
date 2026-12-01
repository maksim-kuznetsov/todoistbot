namespace TodoistBot.Application.Todoist.Tasks.Common;

/// <summary>Разбор и сборка callback-данных задач. Данные не содержат содержимого задач и секретов.</summary>
public static class TaskCallbackData
{
    public const string More = "td:tasks:more";
    public const string Prefix = "td:tasks:";
    private const string DonePrefix = "td:tasks:done:";
    private const string ReopenPrefix = "td:tasks:reopen:";
    private const int MaxTaskIdLength = 40;
    private const int MaxCallbackLength = 64;

    /// <summary>Callback завершения задачи (чекбокс ⬜).</summary>
    public static string BuildDone(string taskId) => Build(DonePrefix, taskId);

    /// <summary>Callback возврата задачи в активные (чекбокс ☑️).</summary>
    public static string BuildReopen(string taskId) => Build(ReopenPrefix, taskId);

    public static bool IsTaskCallback(string data)
        => data.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool IsMore(string data)
        => string.Equals(data, More, StringComparison.Ordinal);

    public static bool TryParseDone(string data, out string taskId)
        => TryParse(data, DonePrefix, out taskId);

    public static bool TryParseReopen(string data, out string taskId)
        => TryParse(data, ReopenPrefix, out taskId);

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

    private static bool IsValidTaskId(string taskId)
        => taskId.Length is > 0 and <= MaxTaskIdLength
           && taskId.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');
}
