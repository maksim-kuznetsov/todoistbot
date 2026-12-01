namespace TodoistBot.Application.Todoist.Tasks.Add;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>
/// Добавление задачи из списка: следующее текстовое сообщение пользователя в режиме
/// <see cref="Domain.Enums.DialogState.AwaitingTaskText"/> создаётся как задача в эффективном
/// проекте, сообщение с текстом удаляется (best-effort), а <b>то же</b> сообщение списка
/// обновляется (при устаревшем снимке — перестраивается). Фича 011; spec FR-005…FR-013.
/// </summary>
public sealed class AddTaskFromListService : IAddTaskFromListHandler
{
    private readonly TaskContentValidator _validator;
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly ProjectSelectionService _projectSelection;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TaskListRefresher _refresher;
    private readonly ITaskListViewStore _viewStore;
    private readonly ITaskAddTargetStore _addTargetStore;
    private readonly ILogger<AddTaskFromListService> _logger;

    public AddTaskFromListService(
        TaskContentValidator validator,
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        ProjectSelectionService projectSelection,
        ITelegramMessageSender messageSender,
        TaskListRefresher refresher,
        ITaskListViewStore viewStore,
        ITaskAddTargetStore addTargetStore,
        ILogger<AddTaskFromListService> logger)
    {
        _validator = validator;
        _access = access;
        _apiClient = apiClient;
        _projectSelection = projectSelection;
        _messageSender = messageSender;
        _refresher = refresher;
        _viewStore = viewStore;
        _addTargetStore = addTargetStore;
        _logger = logger;
    }

    public async Task HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var validated = _validator.Validate(context.Text);
        if (validated.IsFailure)
        {
            // Режим добавления сохраняется — можно повторить ввод или отменить через /cancel.
            await _messageSender
                .SendTextAsync(context.TelegramUserId, MapValidationError(validated.Error), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var target = await _projectSelection
            .ResolveTargetForCreateAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (target.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, MapError(target.Error), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var execution = await _access
            .ExecuteAsync(
                context.TelegramUserId,
                (access, token) => _apiClient.CreateTaskAsync(access.AccessToken, validated.Value, target.Value.ProjectId, token),
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, MapError(execution.Error), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Создание задачи из списка не удалось TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                execution.Error.Code);
            return;
        }

        // Удалить сообщение с текстом задачи (best-effort; ошибка не показывается).
        if (context.MessageId is { } textMessageId)
        {
            await _messageSender
                .TryDeleteMessageAsync(context.TelegramUserId, (int)textMessageId, cancellationToken)
                .ConfigureAwait(false);
        }

        var refreshed = await RefreshTargetListAsync(context.TelegramUserId, cancellationToken).ConfigureAwait(false);

        if (!refreshed)
        {
            // Открытого списка нет (или обновить не удалось) — показываем подтверждение создания.
            await SendConfirmationAsync(context, execution.Value.Value, target.Value, validated.Value, cancellationToken)
                .ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Задача создана из списка TelegramUserId={TelegramUserId} IsInbox={IsInbox}",
            context.TelegramUserId,
            target.Value.IsInbox);
    }

    /// <summary>
    /// Обновляет целевое сообщение списка: при наличии target — то же сообщение (или перестройка
    /// при устаревшем снимке), иначе — последний открытый список. Возвращает <c>true</c>, если
    /// список найден и приведён в актуальное состояние.
    /// </summary>
    private async Task<bool> RefreshTargetListAsync(
        Domain.ValueObjects.TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var addTarget = await _addTargetStore
            .TakeAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (addTarget is not { } targetMessageId)
        {
            return await _refresher
                .RefreshLatestAsync(telegramUserId, cancellationToken)
                .ConfigureAwait(false);
        }

        var view = await _viewStore
            .GetAsync(telegramUserId, targetMessageId, cancellationToken)
            .ConfigureAwait(false);

        if (view.IsSuccess)
        {
            var refreshed = await _refresher
                .RefreshAsync(telegramUserId, view.Value, cancellationToken)
                .ConfigureAwait(false);
            return refreshed.IsSuccess;
        }

        var rebuilt = await _refresher
            .RebuildAsync(telegramUserId, targetMessageId, cancellationToken)
            .ConfigureAwait(false);
        return rebuilt.IsSuccess;
    }

    private async Task SendConfirmationAsync(
        CommandContext context,
        TodoistTask task,
        ProjectTarget target,
        string fallbackTitle,
        CancellationToken cancellationToken)
    {
        var title = string.IsNullOrWhiteSpace(task.Content) ? fallbackTitle : task.Content;
        var url = BuildTaskUrl(task.Id);

        if (url is null)
        {
            await _messageSender
                .SendTextAsync(
                    context.TelegramUserId,
                    AddMessages.BuildCreated(title, null, target.ProjectName, target.IsInbox),
                    cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await _messageSender
            .SendTextWithUrlButtonAsync(
                context.TelegramUserId,
                AddMessages.BuildCreated(title, url, target.ProjectName, target.IsInbox),
                AddMessages.ButtonText,
                url,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private static string MapValidationError(Error error)
        => error.Code == TaskErrors.EmptyContent.Code ? AddMessages.EmptyText : error.Message;

    private static string MapError(Error error)
    {
        if (error.Code == TaskErrors.ContentTooLongCode)
        {
            return error.Message;
        }

        if (error.Code == TaskErrors.CreationRejected.Code)
        {
            return TaskErrors.CreationRejected.Message;
        }

        if (error.Code == TaskErrors.CreationUncertain.Code
            || error.Code == TaskErrors.OperationTimeoutCode)
        {
            return TaskErrors.CreationUncertain.Message;
        }

        if (error.Code == TaskErrors.InsufficientScope.Code)
        {
            return TaskErrors.InsufficientScope.Message;
        }

        if (error.Code == TodoistErrors.RateLimited.Code)
        {
            return TodoistErrors.RateLimited.Message;
        }

        if (error.Code == TodoistErrors.NotLinked.Code)
        {
            return TodoistErrors.NotLinked.Message;
        }

        if (error.Code == TodoistErrors.UnauthorizedCode
            || error.Code == TodoistErrors.RelinkRequired.Code)
        {
            return TodoistErrors.RelinkRequired.Message;
        }

        if (error.Code == ProjectErrors.ProjectUnavailable.Code)
        {
            return ProjectErrors.ProjectUnavailable.Message;
        }

        if (error.Code == ProjectErrors.ProjectListUnavailable.Code)
        {
            return ProjectErrors.ProjectListUnavailable.Message;
        }

        if (error.Code == ProjectErrors.ProjectSaveFailed.Code)
        {
            return ProjectErrors.ProjectSaveFailed.Message;
        }

        return error.Message;
    }

    private static string? BuildTaskUrl(string? taskId)
        => string.IsNullOrWhiteSpace(taskId)
            ? null
            : $"https://app.todoist.com/app/task/{Uri.EscapeDataString(taskId)}";
}
