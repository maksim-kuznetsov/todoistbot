namespace TodoistBot.Application.Todoist.Tasks.Common;

/// <summary>Разбор и сборка callback-данных задач. Данные не содержат содержимого задач и секретов.</summary>
public static class TaskCallbackData
{
    public const string More = "td:tasks:more";
    public const string Prefix = "td:tasks:";
    private const string DonePrefix = "td:tasks:done:";
    private const int MaxTaskIdLength = 40;
    private const int MaxCallbackLength = 64;

    public static string BuildDone(string taskId)
    {
        if (!IsValidTaskId(taskId))
        {
            throw new ArgumentException("Некорректный идентификатор задачи.", nameof(taskId));
        }

        return DonePrefix + taskId;
    }

    public static bool IsTaskCallback(string data)
        => data.StartsWith(Prefix, StringComparison.Ordinal);

    public static bool IsMore(string data)
        => string.Equals(data, More, StringComparison.Ordinal);

    public static bool TryParseDone(string data, out string taskId)
    {
        taskId = string.Empty;
        if (!data.StartsWith(DonePrefix, StringComparison.Ordinal)
            || data.Length > MaxCallbackLength
            || data.Length <= DonePrefix.Length)
        {
            return false;
        }

        var candidate = data[DonePrefix.Length..];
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
