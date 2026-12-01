namespace TodoistBot.Application.Todoist.Tasks.List;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>
/// Обработка кнопки «🔄 Обновить» (фича 009): заново загружает активные задачи текущего эффективного
/// проекта и обновляет <b>то же</b> сообщение, не создавая новых сообщений в чате. Ошибки — через
/// <see cref="Result"/> с понятным RU-сообщением; текущий список при ошибке сохраняется.
/// </summary>
public sealed class TasksRefreshCallbackHandler
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TodoistTaskAccess _access;
    private readonly TaskListLoader _loader;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly TaskManagementOptions _options;
    private readonly ILogger<TasksRefreshCallbackHandler> _logger;

    public TasksRefreshCallbackHandler(
        ITaskListViewStore viewStore,
        TodoistTaskAccess access,
        TaskListLoader loader,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        IOptions<TaskManagementOptions> options,
        ILogger<TasksRefreshCallbackHandler> logger)
    {
        _viewStore = viewStore;
        _access = access;
        _loader = loader;
        _renderer = renderer;
        _messageSender = messageSender;
        _timeProvider = timeProvider;
        _options = options.Value;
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
            await AnswerAsync(callback, viewResult.Error.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var view = viewResult.Value;

        var execution = await _access
            .ExecuteAsync(
                profile.TelegramUserId,
                async (access, token) =>
                {
                    if (!string.Equals(view.TodoistAccountId, access.TodoistUserId, StringComparison.Ordinal))
                    {
                        return Result.Failure<TaskListSnapshot>(TaskErrors.ViewExpired);
                    }

                    return await _loader.LoadAsync(profile.TelegramUserId, access, token).ConfigureAwait(false);
                },
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            // Текущий список не перерисовывается: показываем понятное сообщение, кнопки остаются рабочими.
            await AnswerAsync(callback, TaskErrors.ToUserMessage(execution.Error), cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Обновление списка не удалось TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                profile.TelegramUserId,
                execution.Error.Code);
            return Result.Success();
        }

        var snapshot = execution.Value.Value;
        var accountId = execution.Value.Context.TodoistUserId;

        if (snapshot.Items.Count == 0)
        {
            var notice = TasksMessages.EmptyInProject(snapshot.ProjectName, snapshot.IsInbox);
            var renderedNotice = _renderer.RenderNotice(notice);
            var editedNotice = await _messageSender
                .TryEditRichMessageAsync(
                    profile.TelegramUserId,
                    (int)messageId,
                    renderedNotice.Message,
                    renderedNotice.Fallback,
                    cancellationToken)
                .ConfigureAwait(false);

            if (editedNotice.IsFailure)
            {
                await AnswerAsync(callback, TasksMessages.RefreshFailed, cancellationToken).ConfigureAwait(false);
                return Result.Success();
            }

            await _viewStore.RemoveAsync(profile.TelegramUserId, messageId, cancellationToken).ConfigureAwait(false);
            await AnswerAsync(callback, TasksMessages.Refreshed, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Список обновлён (пусто) TelegramUserId={TelegramUserId}",
                profile.TelegramUserId);
            return Result.Success();
        }

        var pageSize = Math.Max(1, _options.PageSize);
        var totalPages = Math.Max(1, (int)Math.Ceiling(snapshot.Items.Count / (double)pageSize));
        var clampedPage = Math.Clamp(view.PageIndex, 0, totalPages - 1);

        var newView = view with
        {
            TodoistAccountId = accountId,
            PageIndex = clampedPage,
            CreatedAtUtc = _timeProvider.GetUtcNow(),
            Items = snapshot.Items,
            ProjectFilterId = snapshot.ProjectFilterId,
            ProjectName = snapshot.ProjectName,
            IsInbox = snapshot.IsInbox,
        };

        var rendered = _renderer.Render(newView);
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
            await AnswerAsync(callback, TasksMessages.RefreshFailed, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var saved = await _viewStore.SaveAsync(newView, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось сохранить обновлённый список TelegramUserId={TelegramUserId}",
                profile.TelegramUserId);
        }

        await AnswerAsync(callback, TasksMessages.Refreshed, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "Список обновлён TelegramUserId={TelegramUserId} TaskCount={TaskCount} Page={Page}",
            profile.TelegramUserId,
            snapshot.Items.Count,
            clampedPage);
        return Result.Success();
    }

    private Task AnswerAsync(TelegramCallback callback, string text, CancellationToken cancellationToken)
        => _messageSender.AnswerCallbackAsync(callback.Id, text, cancellationToken);
}
