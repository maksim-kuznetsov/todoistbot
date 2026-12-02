namespace TodoistBot.Application.Routing;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Unknown;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Complete;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Domain.Results;

/// <summary>Обработка callback-запросов (нажатий inline-кнопок).</summary>
public sealed class CallbackDispatcher
{
    private const string FallbackText =
        $"{UnknownMessages.UnsupportedButton} Доступные команды: {UnknownMessages.AvailableCommands}.";

    private const string CallbackErrorText = "Не удалось обработать действие. Попробуйте ещё раз.";

    private readonly ITelegramMessageSender _messageSender;
    private readonly UnlinkCallbackHandler _unlinkHandler;
    private readonly TasksPageCallbackHandler _tasksPageHandler;
    private readonly TasksRefreshCallbackHandler _tasksRefreshHandler;
    private readonly TasksAddCallbackHandler _tasksAddHandler;
    private readonly CompleteTaskCallbackHandler _completeTaskHandler;
    private readonly ProjectSelectionCallbackHandler _projectSelectionHandler;
    private readonly ILogger<CallbackDispatcher> _logger;

    public CallbackDispatcher(
        ITelegramMessageSender messageSender,
        UnlinkCallbackHandler unlinkHandler,
        TasksPageCallbackHandler tasksPageHandler,
        TasksRefreshCallbackHandler tasksRefreshHandler,
        TasksAddCallbackHandler tasksAddHandler,
        CompleteTaskCallbackHandler completeTaskHandler,
        ProjectSelectionCallbackHandler projectSelectionHandler,
        ILogger<CallbackDispatcher> logger)
    {
        _messageSender = messageSender;
        _unlinkHandler = unlinkHandler;
        _tasksPageHandler = tasksPageHandler;
        _tasksRefreshHandler = tasksRefreshHandler;
        _tasksAddHandler = tasksAddHandler;
        _completeTaskHandler = completeTaskHandler;
        _projectSelectionHandler = projectSelectionHandler;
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

        try
        {
            return await DispatchCoreAsync(profile, callback, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Исключение внутри обработчика не должно оставлять callback без ответа: у клиента
            // кнопка «висит» до таймаута. Гарантируем ответ и возвращаем ошибку.
            _logger.LogError(
                exception,
                "Ошибка обработки callback TelegramUserId={TelegramUserId}",
                profile.TelegramUserId);

            try
            {
                await _messageSender
                    .AnswerCallbackAsync(callback.Id, CallbackErrorText, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception answerException)
            {
                _logger.LogWarning(answerException, "Не удалось ответить на callback после ошибки");
            }

            return Result.Failure(new Error("callback.failed", CallbackErrorText));
        }
    }

    private async Task<Result> DispatchCoreAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        if (UnlinkCallbackHandler.CanHandle(callback.Data))
        {
            return await _unlinkHandler
                .HandleAsync(profile, callback, cancellationToken)
                .ConfigureAwait(false);
        }

        if (TasksPageCallbackHandler.CanHandle(callback.Data))
        {
            return await _tasksPageHandler
                .HandleAsync(profile, callback, cancellationToken)
                .ConfigureAwait(false);
        }

        if (TasksRefreshCallbackHandler.CanHandle(callback.Data))
        {
            return await _tasksRefreshHandler
                .HandleAsync(profile, callback, cancellationToken)
                .ConfigureAwait(false);
        }

        if (TasksAddCallbackHandler.CanHandle(callback.Data))
        {
            return await _tasksAddHandler
                .HandleAsync(profile, callback, cancellationToken)
                .ConfigureAwait(false);
        }

        if (CompleteTaskCallbackHandler.CanHandle(callback.Data))
        {
            return await _completeTaskHandler
                .HandleAsync(profile, callback, cancellationToken)
                .ConfigureAwait(false);
        }

        if (ProjectSelectionCallbackHandler.CanHandle(callback.Data))
        {
            return await _projectSelectionHandler
                .HandleAsync(profile, callback, cancellationToken)
                .ConfigureAwait(false);
        }

        await _messageSender
            .AnswerCallbackAsync(callback.Id, UnknownMessages.UnsupportedButton, cancellationToken)
            .ConfigureAwait(false);

        await _messageSender
            .SendTextAsync(profile.TelegramUserId, FallbackText, cancellationToken)
            .ConfigureAwait(false);

        return Result.Failure(new Error("callback.unhandled", FallbackText));
    }
}
