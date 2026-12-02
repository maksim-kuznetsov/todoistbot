namespace TodoistBot.Application.Todoist.Tasks.Complete;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Domain.Results;

/// <summary>
/// Обработка чекбокса в строке задачи: ⬜ завершает задачу (close), ☑️ возвращает её в активные (reopen),
/// после чего сообщение перерисовывается. Семантика MVP 3 (принадлежность, идемпотентность) сохраняется.
/// </summary>
public sealed class CompleteTaskCallbackHandler
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly TaskListRenderer _renderer;
    private readonly TaskListRefresher _refresher;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<CompleteTaskCallbackHandler> _logger;

    public CompleteTaskCallbackHandler(
        ITaskListViewStore viewStore,
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        TaskListRenderer renderer,
        TaskListRefresher refresher,
        ITelegramMessageSender messageSender,
        ILogger<CompleteTaskCallbackHandler> logger)
    {
        _viewStore = viewStore;
        _access = access;
        _apiClient = apiClient;
        _renderer = renderer;
        _refresher = refresher;
        _messageSender = messageSender;
        _logger = logger;
    }

    public static bool CanHandle(string callbackData)
        => TaskCallbackData.TryParseDone(callbackData, out _)
           || TaskCallbackData.TryParseReopen(callbackData, out _);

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

        var isReopen = TaskCallbackData.TryParseReopen(callback.Data, out var taskId);
        if (!isReopen && !TaskCallbackData.TryParseDone(callback.Data, out taskId))
        {
            await AnswerAsync(callback, TaskErrors.ViewExpired.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var targetCompleted = !isReopen;

        var viewResult = await _viewStore
            .GetAsync(profile.TelegramUserId, messageId, cancellationToken)
            .ConfigureAwait(false);

        if (viewResult.IsFailure)
        {
            // Снимок устарел/потерян: выполняем действие по task id из callback и перестраиваем список.
            await RecoverStaleAsync(profile, callback, messageId, targetCompleted, taskId, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var view = viewResult.Value;
        var item = view.Items.FirstOrDefault(candidate => string.Equals(candidate.TaskId, taskId, StringComparison.Ordinal));
        if (item is null)
        {
            await AnswerAsync(callback, TaskErrors.NotInView.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        if (item.IsCompleted == targetCompleted)
        {
            await AnswerAsync(
                    callback,
                    targetCompleted ? CompleteTaskMessages.AlreadyCompleted : CompleteTaskMessages.AlreadyActive,
                    cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var execution = await _access
            .ExecuteAsync(
                profile.TelegramUserId,
                (access, token) =>
                {
                    if (!string.Equals(view.TodoistAccountId, access.TodoistUserId, StringComparison.Ordinal))
                    {
                        return Task.FromResult(Result.Failure<bool>(TaskErrors.ViewExpired));
                    }

                    return targetCompleted
                        ? CloseAsync(access.AccessToken, taskId, token)
                        : ReopenAsync(access.AccessToken, taskId, token);
                },
                cancellationToken)
            .ConfigureAwait(false);

        var wasNotFound = execution.IsFailure
            && string.Equals(execution.Error.Code, TaskErrors.TaskNotFound.Code, StringComparison.Ordinal);

        // Для завершения 404 означает «задача уже закрыта/удалена» — считаем её выполненной.
        // Для возврата 404 означает «задача удалена» — состояние не меняем и сообщаем пользователю.
        if (execution.IsFailure && !(targetCompleted && wasNotFound))
        {
            await AnswerAsync(callback, MapError(execution.Error, targetCompleted), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Переключение задачи не удалось TelegramUserId={TelegramUserId} Completed={Completed} ErrorCode={ErrorCode}",
                profile.TelegramUserId,
                targetCompleted,
                execution.Error.Code);
            return Result.Success();
        }

        var updatedView = view with
        {
            Items = view.Items
                .Select(candidate => string.Equals(candidate.TaskId, taskId, StringComparison.Ordinal)
                    ? candidate with { IsCompleted = targetCompleted }
                    : candidate)
                .ToList(),
        };

        var rendered = _renderer.Render(updatedView);
        var edited = await _messageSender
            .TryEditRichMessageAsync(
                profile.TelegramUserId,
                (int)messageId,
                rendered.Message,
                rendered.Fallback,
                cancellationToken)
            .ConfigureAwait(false);

        if (edited.IsFailure)
        {
            await _messageSender
                .SendTextAsync(
                    profile.TelegramUserId,
                    targetCompleted
                        ? CompleteTaskMessages.CompletedFallback
                        : CompleteTaskMessages.ReopenFallback,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var saved = await _viewStore.SaveAsync(updatedView, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось сохранить переключение задачи TelegramUserId={TelegramUserId}",
                profile.TelegramUserId);
        }

        await AnswerAsync(
                callback,
                targetCompleted
                    ? (wasNotFound ? TaskErrors.TaskNotFound.Message : CompleteTaskMessages.Completed)
                    : CompleteTaskMessages.Reopened,
                cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Задача переключена TelegramUserId={TelegramUserId} Completed={Completed} AlreadyMissing={AlreadyMissing}",
            profile.TelegramUserId,
            targetCompleted,
            wasNotFound);
        return Result.Success();
    }

    /// <summary>
    /// Действие по чекбоксу на устаревшем списке (снимка нет): завершает/возвращает задачу по её
    /// id из callback и перестраивает список в том же сообщении. Семантика ошибок — как у обычного пути.
    /// </summary>
    private async Task RecoverStaleAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        long messageId,
        bool targetCompleted,
        string taskId,
        CancellationToken cancellationToken)
    {
        var execution = await _access
            .ExecuteAsync(
                profile.TelegramUserId,
                (access, token) => targetCompleted
                    ? CloseAsync(access.AccessToken, taskId, token)
                    : ReopenAsync(access.AccessToken, taskId, token),
                cancellationToken)
            .ConfigureAwait(false);

        var wasNotFound = execution.IsFailure
            && string.Equals(execution.Error.Code, TaskErrors.TaskNotFound.Code, StringComparison.Ordinal);

        if (execution.IsFailure && !(targetCompleted && wasNotFound))
        {
            await AnswerAsync(callback, MapError(execution.Error, targetCompleted), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Действие по устаревшему списку не удалось TelegramUserId={TelegramUserId} Completed={Completed} ErrorCode={ErrorCode}",
                profile.TelegramUserId,
                targetCompleted,
                execution.Error.Code);
            return;
        }

        var rebuilt = await _refresher
            .RebuildAsync(profile.TelegramUserId, messageId, cancellationToken)
            .ConfigureAwait(false);

        if (rebuilt.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось перестроить список после действия TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                profile.TelegramUserId,
                rebuilt.Error.Code);
        }

        await AnswerAsync(
                callback,
                rebuilt.IsSuccess
                    ? (targetCompleted ? CompleteTaskMessages.Completed : CompleteTaskMessages.Reopened)
                    : (targetCompleted ? CompleteTaskMessages.CompletedFallback : CompleteTaskMessages.ReopenFallback),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result<bool>> CloseAsync(
        string accessToken,
        string taskId,
        CancellationToken cancellationToken)
    {
        var result = await _apiClient
            .CloseTaskAsync(accessToken, taskId, cancellationToken)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? Result.Success(true)
            : Result.Failure<bool>(result.Error);
    }

    private async Task<Result<bool>> ReopenAsync(
        string accessToken,
        string taskId,
        CancellationToken cancellationToken)
    {
        var result = await _apiClient
            .ReopenTaskAsync(accessToken, taskId, cancellationToken)
            .ConfigureAwait(false);

        return result.IsSuccess
            ? Result.Success(true)
            : Result.Failure<bool>(result.Error);
    }

    private Task AnswerAsync(TelegramCallback callback, string text, CancellationToken cancellationToken)
        => _messageSender.AnswerCallbackAsync(callback.Id, text, cancellationToken);

    private static string MapError(Error error, bool completed)
    {
        if (error.Code == TodoistErrors.NotLinked.Code)
        {
            return TodoistErrors.NotLinked.Message;
        }

        if (error.Code == TodoistErrors.UnauthorizedCode
            || error.Code == TodoistErrors.RelinkRequired.Code)
        {
            return TodoistErrors.RelinkRequired.Message;
        }

        if (error.Code == TaskErrors.InsufficientScope.Code)
        {
            return TaskErrors.InsufficientScope.Message;
        }

        if (error.Code == TodoistErrors.RateLimited.Code)
        {
            return TodoistErrors.RateLimited.Message;
        }

        if (error.Code == TaskErrors.CompletionUncertain.Code
            || error.Code == TaskErrors.ReopenUncertain.Code
            || error.Code == TaskErrors.OperationTimeoutCode)
        {
            return completed
                ? TaskErrors.CompletionUncertain.Message
                : TaskErrors.ReopenUncertain.Message;
        }

        if (error.Code == TaskErrors.CompletionFailed.Code)
        {
            return TaskErrors.CompletionFailed.Message;
        }

        if (error.Code == TaskErrors.ReopenFailed.Code)
        {
            return TaskErrors.ReopenFailed.Message;
        }

        return error.Message;
    }
}
