namespace TodoistBot.Application.Todoist.Projects;

/// <summary>
/// Целевой проект для создания новой задачи. <c>ProjectId</c>=<c>null</c> ⇒ «Входящие»,
/// не отправлять <c>project_id</c>. Не содержит секретов. data-model.md <c>ProjectSelection</c>.
/// </summary>
public sealed record ProjectTarget(string? ProjectId, string ProjectName)
{
    /// <summary><c>true</c>, если это «Входящие» (выводится из <see cref="ProjectId"/>, единый источник истины).</summary>
    public bool IsInbox => ProjectId is null;
}
