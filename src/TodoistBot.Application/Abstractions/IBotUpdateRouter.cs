namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.Results;

/// <summary>
/// Роутер входящих обновлений Telegram. Точка входа прикладного слоя.
/// Порядок обработки — согласно specs/001-telegram-bot-scaffold/contracts/update-router.md.
/// </summary>
public interface IBotUpdateRouter
{
    /// <summary>Обработать входящее сообщение (команду или текст).</summary>
    Task<Result> RouteMessageAsync(TelegramUserProfile profile, string? text, CancellationToken cancellationToken);

    /// <summary>Обработать нажатие inline-кнопки (callback-запрос).</summary>
    Task<Result> RouteCallbackAsync(TelegramUserProfile profile, string callbackData, CancellationToken cancellationToken);
}
