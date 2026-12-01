namespace TodoistBot.Application.Todoist.Tasks.Add;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Обновление открытого списка задач после успешного <c>/add</c> (фича 010): перезагружает задачи
/// текущего эффективного проекта и обновляет <b>то же</b> сообщение списка; если обновить на месте
/// нельзя — удаляет устаревшее сообщение и отправляет свежий список. Best-effort: любая ошибка
/// не влияет на результат создания задачи.
/// </summary>
public sealed class AddTaskListRefresher
{
    private readonly ITaskListViewStore _viewStore;
    private readonly TodoistTaskAccess _access;
    private readonly TaskListLoader _loader;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly TaskManagementOptions _options;
    private readonly ILogger<AddTaskListRefresher> _logger;

    public AddTaskListRefresher(
        ITaskListViewStore viewStore,
        TodoistTaskAccess access,
        TaskListLoader loader,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        IOptions<TaskManagementOptions> options,
        ILogger<AddTaskListRefresher> logger)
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
    /// Обновляет открытый список. Возвращает <c>true</c>, если список найден и приведён в актуальное
    /// состояние (обновлён/заменён/показано уведомление); <c>false</c>, если открытого списка нет
    /// или обновить его не удалось — тогда вызывающий может показать обычное подтверждение.
    /// </summary>
    public async Task<bool> RefreshAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
    {
        var latest = await _viewStore
            .GetLatestAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (latest.IsFailure)
        {
            // Открытого (актуального) списка нет — обновлять нечего.
            return false;
        }

        var view = latest.Value;

        var execution = await _access
            .ExecuteAsync(
                telegramUserId,
                async (access, token) =>
                {
                    if (!string.Equals(view.TodoistAccountId, access.TodoistUserId, StringComparison.Ordinal))
                    {
                        return Result.Failure<TaskListSnapshot>(TaskErrors.ViewExpired);
                    }

                    return await _loader.LoadAsync(telegramUserId, access, token).ConfigureAwait(false);
                },
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            // Текущий список не трогаем; ошибка не влияет на создание задачи.
            _logger.LogInformation(
                "Открытый список не обновлён после /add TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                telegramUserId,
                execution.Error.Code);
            return false;
        }

        var snapshot = execution.Value.Value;

        if (snapshot.Items.Count == 0)
        {
            var notice = TasksMessages.EmptyInProject(snapshot.ProjectName, snapshot.IsInbox);
            var renderedNotice = _renderer.RenderNotice(notice);
            var editedNotice = await _messageSender
                .TryEditRichMessageAsync(
                    telegramUserId,
                    (int)view.MessageId,
                    renderedNotice.Message,
                    renderedNotice.Fallback,
                    cancellationToken)
                .ConfigureAwait(false);

            if (editedNotice.IsSuccess)
            {
                await _viewStore
                    .RemoveAsync(telegramUserId, view.MessageId, cancellationToken)
                    .ConfigureAwait(false);
                return true;
            }

            return false;
        }

        var pageSize = Math.Max(1, _options.PageSize);
        var totalPages = Math.Max(1, (int)Math.Ceiling(snapshot.Items.Count / (double)pageSize));
        var clampedPage = Math.Clamp(view.PageIndex, 0, totalPages - 1);

        var newView = view with
        {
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
                telegramUserId,
                (int)view.MessageId,
                rendered.Message,
                rendered.Fallback,
                cancellationToken)
            .ConfigureAwait(false);

        if (edited.IsSuccess)
        {
            await _viewStore.SaveAsync(newView, cancellationToken).ConfigureAwait(false);
            return true;
        }

        // Устаревший список нельзя отредактировать: удаляем и показываем свежий.
        await _messageSender
            .TryDeleteMessageAsync(telegramUserId, (int)view.MessageId, cancellationToken)
            .ConfigureAwait(false);

        var sent = await _messageSender
            .SendRichMessageAsync(telegramUserId, rendered.Message, rendered.Fallback, cancellationToken)
            .ConfigureAwait(false);

        await _viewStore
            .SaveAsync(newView with { MessageId = sent.MessageId }, cancellationToken)
            .ConfigureAwait(false);

        return true;
    }
}
