namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.Results;

/// <summary>Исходящие запросы к Todoist API.</summary>
public interface ITodoistApiClient
{
    /// <summary>Получить профиль текущего аккаунта Todoist.</summary>
    Task<Result<TodoistAccount>> GetCurrentUserAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>Получить все активные задачи пользователя (все страницы).</summary>
    Task<Result<IReadOnlyList<TodoistTask>>> GetActiveTasksAsync(
        string accessToken,
        CancellationToken cancellationToken);

    /// <summary>Получить все активные проекты пользователя.</summary>
    Task<Result<IReadOnlyList<TodoistProject>>> GetProjectsAsync(
        string accessToken,
        CancellationToken cancellationToken);

    /// <summary>Создать задачу в Inbox.</summary>
    Task<Result<TodoistTask>> CreateTaskAsync(
        string accessToken,
        string content,
        CancellationToken cancellationToken);

    /// <summary>Закрыть задачу.</summary>
    Task<Result> CloseTaskAsync(
        string accessToken,
        string taskId,
        CancellationToken cancellationToken);
}
