namespace TodoistBot.Application.Todoist.Projects;

/// <summary>
/// Эффективное состояние выбора проекта (проекция, не хранится отдельно).
/// См. data-model.md <c>ProjectSelection</c>. Не содержит секретов.
/// </summary>
/// <param name="SelectedProjectId"><c>null</c> ⇒ не выбрано. data-model.md <c>ProjectSelection.SelectedProjectId</c>.</param>
/// <param name="ProjectId">Целевой проект для создания задачи. data-model.md <c>ProjectSelection.ProjectId</c>.</param>
/// <param name="ProjectName">Актуальное название; fallback «Входящие». data-model.md <c>ProjectSelection.ProjectName</c>.</param>
/// <param name="IsInbox">Целевой проект — «Входящие». data-model.md <c>ProjectSelection.IsInbox</c>.</param>
/// <param name="IsValid">id не выбран ИЛИ найден/доступен; иначе <c>ProjectUnavailable</c>. data-model.md <c>ProjectSelection.IsValid</c>.</param>
public sealed record ProjectSelection(
    string? SelectedProjectId,
    string ProjectId,
    string ProjectName,
    bool IsInbox,
    bool IsValid);
