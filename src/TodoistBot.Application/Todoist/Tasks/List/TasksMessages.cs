namespace TodoistBot.Application.Todoist.Tasks.List;

using TodoistBot.Application.Todoist.Projects;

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
        // Имя проекта приходит из Todoist: убираем переводы строк и ограничиваем длину,
        // как в остальных сообщениях сценария (ProjectMessages.Escape/TruncateName).
        var raw = string.IsNullOrWhiteSpace(projectName) ? ProjectMessages.InboxName : projectName;
        var name = ProjectMessages.Escape(ProjectMessages.TruncateName(raw));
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

    /// <summary>Ответ при попытке перейти назад с первой страницы (фича 009).</summary>
    public const string FirstPage = "Это первая страница.";

    /// <summary>Успешное обновление списка кнопкой «Обновить» (фича 009).</summary>
    public const string Refreshed = "Список обновлён.";

    /// <summary>Ошибка обновления списка кнопкой «Обновить» (фича 009).</summary>
    public const string RefreshFailed =
        "Не удалось обновить список. Отправьте /tasks, чтобы обновить.";
}
