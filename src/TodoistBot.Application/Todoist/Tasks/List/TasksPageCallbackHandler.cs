namespace TodoistBot.Application.Todoist.Tasks.List;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>
/// Обработка навигации по страницам списка: «‹ Назад» и «Показать ещё» (фича 009).
/// Переход идёт по абсолютной целевой странице; порядок и отступы сохраняются,
/// сообщение обновляется на месте. Legacy <c>td:tasks:more</c> трактуется как следующая страница.
/// </summary>
public sealed class TasksPageCallbackHandler
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TodoistTaskAccess _access;
    private readonly TaskListRenderer _renderer;
    private readonly TaskListRefresher _refresher;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TaskManagementOptions _options;
    private readonly ILogger<TasksPageCallbackHandler> _logger;

    public TasksPageCallbackHandler(
        ITaskListViewStore viewStore,
        TodoistTaskAccess access,
        TaskListRenderer renderer,
        TaskListRefresher refresher,
        ITelegramMessageSender messageSender,
        IOptions<TaskManagementOptions> options,
        ILogger<TasksPageCallbackHandler> logger)
    {
        _viewStore = viewStore;
        _access = access;
        _renderer = renderer;
        _refresher = refresher;
        _messageSender = messageSender;
        _options = options.Value;
        _logger = logger;
    }

    public static bool CanHandle(string callbackData)
        => TaskCallbackData.IsPage(callbackData) || TaskCallbackData.IsMore(callbackData);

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

        if (!TryResolveTarget(callback.Data, out var isAbsolutePage, out var requestedTarget))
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
            // Снимок устарел/потерян: показываем свежий список (первую страницу) в том же сообщении.
            var rebuilt = await _refresher
                .RebuildAsync(profile.TelegramUserId, messageId, cancellationToken)
                .ConfigureAwait(false);

            await _messageSender
                .AnswerCallbackAsync(
                    callback.Id,
                    rebuilt.IsSuccess ? TasksMessages.Refreshed : TasksMessages.PageFailed,
                    cancellationToken)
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

        var pageSize = Math.Max(1, _options.PageSize);
        var totalPages = Math.Max(1, (int)Math.Ceiling(view.Items.Count / (double)pageSize));
        var requestedPage = isAbsolutePage ? requestedTarget : view.PageIndex + 1;
        var targetPage = Math.Clamp(requestedPage, 0, totalPages - 1);

        if (targetPage == view.PageIndex)
        {
            // Краевое/повторное нажатие: безопасный no-op с понятным RU-сообщением (без перерисовки).
            var text = requestedPage > view.PageIndex
                ? TasksMessages.LastPage
                : requestedPage < view.PageIndex
                    ? TasksMessages.FirstPage
                    : TasksMessages.PageUpdated;
            await _messageSender
                .AnswerCallbackAsync(callback.Id, text, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var nextView = view with { PageIndex = targetPage };
        var rendered = _renderer.Render(nextView);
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
                targetPage);
        }

        await _messageSender
            .AnswerCallbackAsync(callback.Id, TasksMessages.PageUpdated, cancellationToken)
            .ConfigureAwait(false);
        _logger.LogInformation(
            "Показана страница списка TelegramUserId={TelegramUserId} Page={Page}",
            profile.TelegramUserId,
            targetPage);
        return Result.Success();
    }

    private static bool TryResolveTarget(string data, out bool isAbsolutePage, out int targetPage)
    {
        if (TaskCallbackData.TryParsePage(data, out targetPage))
        {
            isAbsolutePage = true;
            return true;
        }

        // Legacy-кнопка «Показать ещё» без номера страницы: следующая страница относительно снимка.
        if (TaskCallbackData.IsMore(data))
        {
            isAbsolutePage = false;
            targetPage = 0;
            return true;
        }

        isAbsolutePage = false;
        targetPage = 0;
        return false;
    }
}
