namespace TodoistBot.Application.Todoist.Tasks.Complete;

/// <summary>Тексты сценария переключения чекбокса задачи (завершение и возврат).</summary>
public static class CompleteTaskMessages
{
    public const string Completed = "Задача выполнена.";
    public const string AlreadyCompleted = "Задача уже выполнена.";
    public const string CompletedFallback = "Задача выполнена. Откройте /tasks, чтобы обновить список.";

    public const string Reopened = "Задача возвращена в активные.";
    public const string AlreadyActive = "Задача уже активна.";
    public const string ReopenFallback = "Задача возвращена. Откройте /tasks, чтобы обновить список.";
}
