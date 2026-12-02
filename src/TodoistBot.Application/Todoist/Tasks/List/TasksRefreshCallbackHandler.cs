namespace TodoistBot.Application.Todoist.Tasks.List;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>
/// Обработка кнопки «🔄 Обновить»: заново загружает активные задачи текущего эффективного проекта
/// и обновляет <b>то же</b> сообщение, не создавая новых сообщений. Если снимок устарел (истёк или
/// потерян после рестарта), список перестраивается в том же сообщении (фича 011) — без команды /tasks.
/// </summary>
public sealed class TasksRefreshCallbackHandler
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TaskListRefresher _refresher;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<TasksRefreshCallbackHandler> _logger;

    public TasksRefreshCallbackHandler(
        ITaskListViewStore viewStore,
        TaskListRefresher refresher,
        ITelegramMessageSender messageSender,
        ILogger<TasksRefreshCallbackHandler> logger)
    {
        _viewStore = viewStore;
        _refresher = refresher;
        _messageSender = messageSender;
        _logger = logger;
    }

    public static bool CanHandle(string callbackData)
        => TaskCallbackData.IsRefresh(callbackData);

    public async Task<Result> HandleAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        if (callback.MessageId is not { } messageId)
        {
            await AnswerAsync(callback, TaskErrors.ViewExpired.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var viewResult = await _viewStore
            .GetAsync(profile.TelegramUserId, messageId, cancellationToken)
            .ConfigureAwait(false);

        if (viewResult.IsFailure)
        {
            // Снимок устарел/потерян: перестраиваем список в том же сообщении.
            var rebuilt = await _refresher
                .RebuildAsync(profile.TelegramUserId, messageId, cancellationToken)
                .ConfigureAwait(false);

            await AnswerAsync(
                    callback,
                    rebuilt.IsSuccess ? TasksMessages.Refreshed : TaskErrors.ToUserMessage(rebuilt.Error),
                    cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Устаревший список перестроен TelegramUserId={TelegramUserId} Success={Success}",
                profile.TelegramUserId,
                rebuilt.IsSuccess);
            return Result.Success();
        }

        var refreshed = await _refresher
            .RefreshAsync(profile.TelegramUserId, viewResult.Value, cancellationToken)
            .ConfigureAwait(false);

        if (refreshed.IsFailure)
        {
            await AnswerAsync(callback, TaskErrors.ToUserMessage(refreshed.Error), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Обновление списка не удалось TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                profile.TelegramUserId,
                refreshed.Error.Code);
            return Result.Success();
        }

        await AnswerAsync(callback, TasksMessages.Refreshed, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "Список обновлён TelegramUserId={TelegramUserId}",
            profile.TelegramUserId);
        return Result.Success();
    }

    private Task AnswerAsync(TelegramCallback callback, string text, CancellationToken cancellationToken)
        => _messageSender.AnswerCallbackAsync(callback.Id, text, cancellationToken);
}
