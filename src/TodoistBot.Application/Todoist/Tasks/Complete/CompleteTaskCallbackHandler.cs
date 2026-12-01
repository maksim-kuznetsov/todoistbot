namespace TodoistBot.Application.Todoist.Tasks.Complete;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>Обработка кнопки «Выполнить N»: закрытие задачи и обновление сообщения.</summary>
public sealed class CompleteTaskCallbackHandler
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<CompleteTaskCallbackHandler> _logger;

    public CompleteTaskCallbackHandler(
        ITaskListViewStore viewStore,
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        ILogger<CompleteTaskCallbackHandler> logger)
    {
        _viewStore = viewStore;
        _access = access;
        _apiClient = apiClient;
        _renderer = renderer;
        _messageSender = messageSender;
        _logger = logger;
    }

    public static bool CanHandle(string callbackData)
        => TaskCallbackData.TryParseDone(callbackData, out _);

    public async Task<Result> HandleAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        if (!TaskCallbackData.TryParseDone(callback.Data, out var taskId)
            || callback.MessageId is not { } messageId)
        {
            await AnswerAsync(callback, TaskErrors.ViewExpired.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var viewResult = await _viewStore
            .GetAsync(profile.TelegramUserId, messageId, cancellationToken)
            .ConfigureAwait(false);

        if (viewResult.IsFailure)
        {
            await AnswerAsync(callback, viewResult.Error.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var view = viewResult.Value;
        var item = view.Items.FirstOrDefault(candidate => string.Equals(candidate.TaskId, taskId, StringComparison.Ordinal));
        if (item is null)
        {
            await AnswerAsync(callback, TaskErrors.NotInView.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        if (item.IsCompleted)
        {
            await AnswerAsync(callback, CompleteTaskMessages.AlreadyCompleted, cancellationToken).ConfigureAwait(false);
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

                    return CloseAsync(access.AccessToken, taskId, token);
                },
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure
            && !string.Equals(execution.Error.Code, TaskErrors.TaskNotFound.Code, StringComparison.Ordinal))
        {
            await AnswerAsync(callback, MapError(execution.Error), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Завершение задачи не удалось TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                profile.TelegramUserId,
                execution.Error.Code);
            return Result.Success();
        }

        var updatedView = view with
        {
            Items = view.Items
                .Select(candidate => string.Equals(candidate.TaskId, taskId, StringComparison.Ordinal)
                    ? candidate with { IsCompleted = true }
                    : candidate)
                .ToList(),
        };

        var rendered = _renderer.Render(updatedView);
        var edited = await _messageSender
            .TryEditTextWithKeyboardAsync(
                profile.TelegramUserId,
                (int)messageId,
                rendered.Text,
                rendered.ButtonRows,
                cancellationToken)
            .ConfigureAwait(false);

        if (edited.IsFailure)
        {
            await _messageSender
                .SendTextAsync(profile.TelegramUserId, CompleteTaskMessages.CompletedFallback, cancellationToken)
                .ConfigureAwait(false);
        }

        var saved = await _viewStore.SaveAsync(updatedView, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось сохранить завершение задачи TelegramUserId={TelegramUserId}",
                profile.TelegramUserId);
        }

        var wasNotFound = execution.IsFailure
            && string.Equals(execution.Error.Code, TaskErrors.TaskNotFound.Code, StringComparison.Ordinal);
        await AnswerAsync(
                callback,
                wasNotFound ? TaskErrors.TaskNotFound.Message : CompleteTaskMessages.Completed,
                cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Задача завершена TelegramUserId={TelegramUserId} AlreadyMissing={AlreadyMissing}",
            profile.TelegramUserId,
            wasNotFound);
        return Result.Success();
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

    private Task AnswerAsync(TelegramCallback callback, string text, CancellationToken cancellationToken)
        => _messageSender.AnswerCallbackAsync(callback.Id, text, cancellationToken);

    private static string MapError(Error error)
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
            || error.Code == TaskErrors.OperationTimeoutCode)
        {
            return TaskErrors.CompletionUncertain.Message;
        }

        if (error.Code == TaskErrors.CompletionFailed.Code)
        {
            return TaskErrors.CompletionFailed.Message;
        }

        return error.Message;
    }
}
