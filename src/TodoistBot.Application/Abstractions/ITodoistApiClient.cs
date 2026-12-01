namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.Results;

/// <summary>Исходящие запросы к Todoist API.</summary>
public interface ITodoistApiClient
{
    /// <summary>Получить профиль текущего аккаунта Todoist.</summary>
    Task<Result<TodoistAccount>> GetCurrentUserAsync(string accessToken, CancellationToken cancellationToken);
}