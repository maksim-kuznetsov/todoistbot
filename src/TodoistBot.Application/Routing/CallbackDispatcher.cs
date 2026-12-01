namespace TodoistBot.Application.Routing;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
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
        "Кнопка не поддерживается. Доступные команды: /start, /help, /add, /project, /tasks, /link, /status, /unlink, /cancel.";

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
            .AnswerCallbackAsync(callback.Id, "Кнопка не поддерживается.", cancellationToken)
            .ConfigureAwait(false);

        await _messageSender
            .SendTextAsync(profile.TelegramUserId, FallbackText, cancellationToken)
            .ConfigureAwait(false);

        return Result.Failure(new Error("callback.unhandled", FallbackText));
    }
}
