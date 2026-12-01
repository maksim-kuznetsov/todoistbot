namespace TodoistBot.Application.Todoist.Tasks.List;

/// <summary>Тексты сценария /tasks.</summary>
public static class TasksMessages
{
    public const string Empty =
        "Активных задач нет.\nСоздайте первую: /add Купить молоко.";

    /// <summary>
    /// Пустой отфильтрованный список (фича 005): имя показанного проекта/«Входящие», предложение /add и /project.
    /// Задачи других проектов не показываются; выбор не сбрасывается. RU, без секретов/техдеталей.
    /// </summary>
    public static string EmptyInProject(string projectName, bool isInbox)
    {
        var name = string.IsNullOrWhiteSpace(projectName) ? "Входящие" : projectName.Trim();
        return isInbox
            ? $"Активных задач нет в «{name}».\nСоздайте первую: /add Купить молоко или выберите другой проект: /project."
            : $"Активных задач нет в проекте «{name}».\nСоздайте задачу: /add Купить молоко или выберите другой проект: /project.";
    }

    public const string ViewUnavailable =
        "Список показан, но кнопки временно недоступны. Отправьте /tasks, чтобы обновить.";

    public const string PageUpdated = "Страница обновлена.";

    public const string PageFailed =
        "Не удалось обновить список. Отправьте /tasks, чтобы обновить.";

    public const string LastPage = "Это все задачи.";
}
