namespace TodoistBot.Application.Todoist.Tasks.Common;

using TodoistBot.Application.Abstractions;

/// <summary>
/// Чистая фильтрация задач по эффективному проекту (фича 005). Без I/O.
/// Задача попадает в список, только если она активна (не <c>Checked</c>, не <c>IsDeleted</c>, непустой <c>Id</c>),
/// её проект совпадает с эффективным по стабильному <c>TodoistTask.ProjectId</c> (ordinal, не по названию),
/// а проект известен среди СВОИХ актуальных проектов; при эффективном «Входящие» — задачи без проекта
/// (<c>ProjectId</c> пуст/<c>null</c>) или задачи проекта Inbox. Задача с непустым <c>ProjectId</c>, которого нет
/// в актуальном своём списке, НЕ показывается и НЕ считается Inbox. Фильтр НЕ расширяет доступ.
/// См. data-model.md, contracts/tasks-list-filtering.md §3, research R4.
/// </summary>
public static class TaskProjectFilter
{
    /// <param name="tasks">Активные задачи (источник — Todoist); не изменяются.</param>
    /// <param name="projects">Актуальный СВОЙ список проектов Todoist; не изменяется.</param>
    /// <param name="effectiveProjectId">id эффективного проекта; <c>null</c>/пусто ⇒ «Входящие».</param>
    /// <param name="inboxProjectId">id системного проекта Inbox; может быть <c>null</c>.</param>
    /// <returns>Отфильтрованный набор (порядок входных сохранён; сортировка — <c>TaskListRenderer.MapAndSort</c>).</returns>
    public static IReadOnlyList<TodoistTask> FilterByProject(
        IEnumerable<TodoistTask> tasks,
        IReadOnlyList<TodoistProject> projects,
        string? effectiveProjectId,
        string? inboxProjectId)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(projects);

        var knownProjectIds = new HashSet<string>(StringComparer.Ordinal);
        var inboxId = string.IsNullOrWhiteSpace(inboxProjectId) ? null : inboxProjectId.Trim();

        foreach (var project in projects)
        {
            if (project is null || string.IsNullOrWhiteSpace(project.Id))
            {
                continue;
            }

            knownProjectIds.Add(project.Id.Trim());

            if (project.IsInbox && inboxId is null)
            {
                inboxId = project.Id.Trim();
            }
        }

        var effectiveId = string.IsNullOrWhiteSpace(effectiveProjectId) ? null : effectiveProjectId.Trim();

        // Эффективное «Входящие»: нет выбора, явный id Inbox, или Inbox не определён.
        var inboxEffective = effectiveId is null
            || (inboxId is not null && string.Equals(effectiveId, inboxId, StringComparison.Ordinal));

        var result = new List<TodoistTask>();
        var seenTaskIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var task in tasks)
        {
            if (task is null
                || task.Checked
                || task.IsDeleted
                || string.IsNullOrWhiteSpace(task.Id)
                || !seenTaskIds.Add(task.Id))
            {
                continue;
            }

            var projectId = string.IsNullOrWhiteSpace(task.ProjectId) ? null : task.ProjectId.Trim();

            bool matches;
            if (inboxEffective)
            {
                // Inbox-задачи: без проекта ИЛИ проект Inbox. Неизвестный непустой проект не считается Inbox.
                matches = projectId is null
                    || (inboxId is not null && string.Equals(projectId, inboxId, StringComparison.Ordinal));
            }
            else
            {
                // Конкретный проект: стабильный id; проект известен среди своих.
                matches = projectId is not null
                    && string.Equals(projectId, effectiveId, StringComparison.Ordinal)
                    && knownProjectIds.Contains(projectId);
            }

            if (matches)
            {
                result.Add(task);
            }
        }

        return result;
    }
}
