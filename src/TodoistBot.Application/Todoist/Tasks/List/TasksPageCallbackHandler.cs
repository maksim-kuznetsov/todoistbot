namespace TodoistBot.Application.Todoist.Tasks.List;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>Обработка кнопки «Показать ещё».</summary>
public sealed class TasksPageCallbackHandler
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TodoistTaskAccess _access;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TaskManagementOptions _options;
    private readonly ILogger<TasksPageCallbackHandler> _logger;

    public TasksPageCallbackHandler(
        ITaskListViewStore viewStore,
        TodoistTaskAccess access,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        IOptions<TaskManagementOptions> options,
        ILogger<TasksPageCallbackHandler> logger)
    {
        _viewStore = viewStore;
        _access = access;
        _renderer = renderer;
        _messageSender = messageSender;
        _options = options.Value;
        _logger = logger;
    }

    public static bool CanHandle(string callbackData)
        => TaskCallbackData.IsMore(callbackData);

    public async Task<Result> HandleAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        if (callback.MessageId is not { } messageId)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, TaskErrors.ViewExpired.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var viewResult = await _viewStore
            .GetAsync(profile.TelegramUserId, messageId, cancellationToken)
            .ConfigureAwait(false);

        if (viewResult.IsFailure)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, viewResult.Error.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var view = viewResult.Value;
        var context = await _access
            .GetContextAsync(profile.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (context.IsFailure)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, context.Error.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        if (!string.Equals(view.TodoistAccountId, context.Value.TodoistUserId, StringComparison.Ordinal))
        {
            await _viewStore.RemoveAsync(profile.TelegramUserId, messageId, cancellationToken).ConfigureAwait(false);
            await _messageSender
                .AnswerCallbackAsync(callback.Id, TaskErrors.ViewExpired.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var nextPage = view.PageIndex + 1;
        var pageSize = Math.Max(1, _options.PageSize);
        if (nextPage * pageSize >= view.Items.Count)
        {
            await _messageSender
                .AnswerCallbackAsync(callback.Id, TasksMessages.LastPage, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var nextView = view with { PageIndex = nextPage };
        var rendered = _renderer.Render(nextView);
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
                .AnswerCallbackAsync(callback.Id, TasksMessages.PageFailed, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var saved = await _viewStore.SaveAsync(nextView, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось сохранить страницу списка TelegramUserId={TelegramUserId} Page={Page}",
                profile.TelegramUserId,
                nextPage);
        }

        await _messageSender
            .AnswerCallbackAsync(callback.Id, TasksMessages.PageUpdated, cancellationToken)
            .ConfigureAwait(false);
        _logger.LogInformation(
            "Показана страница списка TelegramUserId={TelegramUserId} Page={Page}",
            profile.TelegramUserId,
            nextPage);
        return Result.Success();
    }
}
