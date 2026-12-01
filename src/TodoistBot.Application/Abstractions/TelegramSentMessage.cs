namespace TodoistBot.Application.Abstractions;

/// <summary>Транспортно-независимая ссылка на отправленное сообщение Telegram.</summary>
public sealed record TelegramSentMessage(int MessageId);
