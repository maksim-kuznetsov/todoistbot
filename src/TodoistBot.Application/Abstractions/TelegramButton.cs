namespace TodoistBot.Application.Abstractions;

/// <summary>Inline-кнопка с callback-данными.</summary>
public sealed record TelegramButton(string Text, string CallbackData);