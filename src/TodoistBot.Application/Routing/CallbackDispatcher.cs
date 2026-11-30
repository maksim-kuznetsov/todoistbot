namespace TodoistBot.Application.Routing;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.Results;

/// <summary>
/// Обработка callback-запросов (нажатий inline-кнопок). На MVP-1 сценариев с кнопками нет,
/// поэтому бот отвечает вежливой подсказкой и не падает на неизвестном <c>callback_data</c>.
/// </summary>
public sealed class CallbackDispatcher
{
    private const string FallbackText =
        "Кнопка пока не поддерживается. Доступные команды: /start, /help.";

    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<CallbackDispatcher> _logger;

    public CallbackDispatcher(ITelegramMessageSender messageSender, ILogger<CallbackDispatcher> logger)
    {
        _messageSender = messageSender;
        _logger = logger;
    }

    public async Task<Result> DispatchAsync(TelegramUserProfile profile, string callbackData, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Обработка callback-запроса TelegramUserId={TelegramUserId} CallbackData={CallbackData}",
            profile.TelegramUserId,
            callbackData);

        await _messageSender.SendTextAsync(profile.TelegramUserId, FallbackText, cancellationToken).ConfigureAwait(false);
        return Result.Failure(new Error("callback.unhandled", FallbackText));
    }
}
