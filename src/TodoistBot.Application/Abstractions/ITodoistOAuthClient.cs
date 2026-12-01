namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.Results;

/// <summary>Исходящие OAuth-операции Todoist.</summary>
public interface ITodoistOAuthClient
{
    /// <summary>Обменять authorization code на пару токенов.</summary>
    Task<Result<TodoistTokenSet>> ExchangeCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>Продлить доступ по refresh token.</summary>
    Task<Result<TodoistTokenSet>> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Отозвать токен на стороне Todoist.</summary>
    Task<Result> RevokeAsync(string token, string tokenTypeHint, CancellationToken cancellationToken);
}