namespace TodoistBot.Application.Todoist.Tasks.List;

/// <summary>Тексты сценария /tasks.</summary>
public static class TasksMessages
{
    public const string Empty =
        "Активных задач нет.\nСоздайте первую: /add Купить молоко.";

    public const string ViewUnavailable =
        "Список показан, но кнопки временно недоступны. Отправьте /tasks, чтобы обновить.";

    public const string PageUpdated = "Страница обновлена.";

    public const string PageFailed =
        "Не удалось обновить список. Отправьте /tasks, чтобы обновить.";

    public const string LastPage = "Это все задачи.";
}
