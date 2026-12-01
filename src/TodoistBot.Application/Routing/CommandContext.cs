namespace TodoistBot.Application.Routing;

using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Контекст обработки команды: идентификатор пользователя, исходный текст и загруженная
/// запись пользователя.
/// </summary>
public sealed record CommandContext(
    TelegramUserId TelegramUserId,
    string? Text,
    User User,
    long? MessageId = null)
{
    /// <summary>Команда, разобранная из текста (например, <c>/start</c>), либо <c>null</c>.</summary>
    public string? Command => CommandParser.ExtractCommand(Text);
}
