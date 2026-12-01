namespace TodoistBot.Application.Todoist.Tasks.Complete;

/// <summary>Тексты сценария завершения задачи.</summary>
public static class CompleteTaskMessages
{
    public const string Completed = "Задача выполнена.";
    public const string AlreadyCompleted = "Задача уже выполнена.";
    public const string CompletedFallback = "Задача выполнена. Откройте /tasks, чтобы обновить список.";
}
