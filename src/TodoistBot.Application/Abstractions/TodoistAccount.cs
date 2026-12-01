namespace TodoistBot.Application.Abstractions;

/// <summary>Несекретные данные аккаунта Todoist.</summary>
public sealed record TodoistAccount(string Id, string DisplayName);