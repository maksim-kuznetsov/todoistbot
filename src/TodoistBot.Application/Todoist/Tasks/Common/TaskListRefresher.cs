namespace TodoistBot.Application.Todoist.Tasks.Common;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Обновление/перестройка сообщения списка задач: заново загружает задачи текущего эффективного
/// проекта и обновляет <b>то же</b> сообщение; если отредактировать нельзя — удаляет устаревшее
/// и отправляет свежий список. Используется кнопкой «Обновить», действиями на устаревшем списке
/// (снимок истёк/после рестарта) и обновлением открытого списка после <c>/add</c>.
/// </summary>
public sealed class TaskListRefresher
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TodoistTaskAccess _access;
    private readonly TaskListLoader _loader;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly TaskManagementOptions _options;
    private readonly ILogger<TaskListRefresher> _logger;

    public TaskListRefresher(
        ITaskListViewStore viewStore,
        TodoistTaskAccess access,
        TaskListLoader loader,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        IOptions<TaskManagementOptions> options,
        ILogger<TaskListRefresher> logger)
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

    /// <summary>
    /// Обновляет последний открытый список пользователя (для <c>/add</c>). Возвращает <c>true</c>,
    /// если список найден и приведён в актуальное состояние; <c>false</c>, если открытого списка нет
    /// или обновить не удалось.
    /// </summary>
    public async Task<bool> RefreshLatestAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
    {
        var latest = await _viewStore
            .GetLatestAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (latest.IsFailure)
        {
            return false;
        }

        var result = await RefreshAsync(telegramUserId, latest.Value, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess;
    }

    /// <summary>Обновляет конкретный открытый список (снимок есть), сохраняя страницу.</summary>
    public Task<Result> RefreshAsync(
        TelegramUserId telegramUserId,
        TaskListView view,
        CancellationToken cancellationToken)
        => ReloadAndShowAsync(
            telegramUserId,
            view.MessageId,
            view.PageIndex,
            view.TodoistAccountId,
            cancellationToken);

    /// <summary>
    /// Перестраивает список для конкретного сообщения, когда снимка нет (устаревшие кнопки):
    /// заново загружает эффективный проект и показывает первую страницу в том же сообщении.
    /// </summary>
    public Task<Result> RebuildAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
        => ReloadAndShowAsync(
            telegramUserId,
            messageId,
            pageIndex: 0,
            expectedAccountId: null,
            cancellationToken);

    private async Task<Result> ReloadAndShowAsync(
        TelegramUserId telegramUserId,
        long messageId,
        int pageIndex,
        string? expectedAccountId,
        CancellationToken cancellationToken)
    {
        var execution = await _access
            .ExecuteAsync(
                telegramUserId,
                async (access, token) =>
                {
                    if (expectedAccountId is not null
                        && !string.Equals(expectedAccountId, access.TodoistUserId, StringComparison.Ordinal))
                    {
                        return Result.Failure<TaskListSnapshot>(TaskErrors.ViewExpired);
                    }

                    return await _loader.LoadAsync(telegramUserId, access, token).ConfigureAwait(false);
                },
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            _logger.LogInformation(
                "Список не обновлён TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                telegramUserId,
                execution.Error.Code);
            return Result.Failure(execution.Error);
        }

        var snapshot = execution.Value.Value;
        var accountId = execution.Value.Context.TodoistUserId;

        if (snapshot.Items.Count == 0)
        {
            var notice = _renderer.RenderNotice(TasksMessages.EmptyInProject(snapshot.ProjectName, snapshot.IsInbox));
            var editedNotice = await _messageSender
                .TryEditRichMessageAsync(
                    telegramUserId,
                    (int)messageId,
                    notice.Message,
                    notice.Fallback,
                    cancellationToken)
                .ConfigureAwait(false);

            if (editedNotice.IsFailure)
            {
                // Устаревшее сообщение нельзя отредактировать: удаляем и показываем уведомление
                // новым сообщением, иначе в чате останется устаревший список с активными кнопками.
                await _messageSender
                    .TryDeleteMessageAsync(telegramUserId, (int)messageId, cancellationToken)
                    .ConfigureAwait(false);

                await _messageSender
                    .SendRichMessageAsync(telegramUserId, notice.Message, notice.Fallback, cancellationToken)
                    .ConfigureAwait(false);
            }

            await _viewStore
                .RemoveAsync(telegramUserId, messageId, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var pageSize = Math.Max(1, _options.PageSize);
        var totalPages = Math.Max(1, (int)Math.Ceiling(snapshot.Items.Count / (double)pageSize));
        var clampedPage = Math.Clamp(pageIndex, 0, totalPages - 1);

        var newView = new TaskListView(
            telegramUserId.Value,
            accountId,
            messageId,
            clampedPage,
            _timeProvider.GetUtcNow(),
            snapshot.Items,
            snapshot.ProjectFilterId,
            snapshot.ProjectName,
            snapshot.IsInbox);

        var rendered = _renderer.Render(newView);
        var edited = await _messageSender
            .TryEditRichMessageAsync(
                telegramUserId,
                (int)messageId,
                rendered.Message,
                rendered.Fallback,
                cancellationToken)
            .ConfigureAwait(false);

        if (edited.IsSuccess)
        {
            var saved = await _viewStore.SaveAsync(newView, cancellationToken).ConfigureAwait(false);
            if (saved.IsFailure)
            {
                // Снимок не сохранился — сообщение и стор расходятся: инвалидируем, чтобы следующее
                // действие перестроило список, а навигация не «залипла» на устаревшем снимке.
                _logger.LogWarning(
                    "Не удалось сохранить снимок списка TelegramUserId={TelegramUserId} MessageId={MessageId} ErrorCode={ErrorCode}",
                    telegramUserId,
                    messageId,
                    saved.Error.Code);
                await _viewStore.RemoveAsync(telegramUserId, messageId, cancellationToken).ConfigureAwait(false);
            }

            return Result.Success();
        }

        // Устаревшее сообщение нельзя отредактировать: удаляем и показываем свежий список.
        await _messageSender
            .TryDeleteMessageAsync(telegramUserId, (int)messageId, cancellationToken)
            .ConfigureAwait(false);

        var sent = await _messageSender
            .SendRichMessageAsync(telegramUserId, rendered.Message, rendered.Fallback, cancellationToken)
            .ConfigureAwait(false);

        await _viewStore
            .SaveAsync(newView with { MessageId = sent.MessageId }, cancellationToken)
            .ConfigureAwait(false);

        return Result.Success();
    }
}
