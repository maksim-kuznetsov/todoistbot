namespace TodoistBot.Application.Abstractions;

/// <summary>Транспортно-независимое представление нажатия inline-кнопки.</summary>
public sealed record TelegramCallback(string Id, string Data, long? MessageId);