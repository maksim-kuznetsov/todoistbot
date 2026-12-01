namespace TodoistBot.Application.Routing;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Domain.Results;

/// <summary>Обработка callback-запросов (нажатий inline-кнопок).</summary>
public sealed class CallbackDispatcher
{
    private const string FallbackText =
        "Кнопка не поддерживается. Доступные команды: /start, /help, /link, /status, /unlink, /cancel.";

    private readonly ITelegramMessageSender _messageSender;
    private readonly UnlinkCallbackHandler _unlinkHandler;
    private readonly ILogger<CallbackDispatcher> _logger;

    public CallbackDispatcher(
        ITelegramMessageSender messageSender,
        UnlinkCallbackHandler unlinkHandler,
        ILogger<CallbackDispatcher> logger)
    {
        _messageSender = messageSender;
        _unlinkHandler = unlinkHandler;
        _logger = logger;
    }

    public async Task<Result> DispatchAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Обработка callback-запроса TelegramUserId={TelegramUserId}",
            profile.TelegramUserId);

        if (UnlinkCallbackHandler.CanHandle(callback.Data))
        {
            return await _unlinkHandler
                .HandleAsync(profile, callback, cancellationToken)
                .ConfigureAwait(false);
        }

        await _messageSender
            .AnswerCallbackAsync(callback.Id, "Кнопка не поддерживается.", cancellationToken)
            .ConfigureAwait(false);

        await _messageSender
            .SendTextAsync(profile.TelegramUserId, FallbackText, cancellationToken)
            .ConfigureAwait(false);

        return Result.Failure(new Error("callback.unhandled", FallbackText));
    }
}