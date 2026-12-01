namespace TodoistBot.Application.Abstractions;

/// <summary>Выданные Todoist данные авторизации.</summary>
public sealed record TodoistTokenSet(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAtUtc,
    string Scope);