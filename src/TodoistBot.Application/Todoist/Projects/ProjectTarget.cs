namespace TodoistBot.Application.Todoist.Projects;

/// <summary>
/// Целевой проект для создания новой задачи. <paramref name="ProjectId"/>=<c>null</c> ⇒ «Входящие»,
/// не отправлять <c>project_id</c>. Не содержит секретов. data-model.md <c>ProjectSelection</c>.
/// </summary>
public sealed record ProjectTarget(string? ProjectId, string ProjectName, bool IsInbox);
