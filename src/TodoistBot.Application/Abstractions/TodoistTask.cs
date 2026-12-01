namespace TodoistBot.Application.Abstractions;

/// <summary>Внешняя задача Todoist — read-model, не сохраняется в БД.</summary>
public sealed record TodoistTask(
    string Id,
    string Content,
    string? ProjectId,
    int Priority,
    TodoistDue? Due,
    bool Checked,
    bool IsDeleted,
    DateTimeOffset? AddedAt = null,
    string? ParentId = null);

/// <summary>Срок задачи Todoist.</summary>
public sealed record TodoistDue(
    string Date,
    string? Timezone,
    bool IsRecurring);

/// <summary>Внешний проект Todoist — только для отображения названия.</summary>
public sealed record TodoistProject(
    string Id,
    string Name,
    bool IsInbox);
