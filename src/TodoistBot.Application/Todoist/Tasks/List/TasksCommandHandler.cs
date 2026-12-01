namespace TodoistBot.Application.Todoist.Tasks.List;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Срез /tasks: загрузка активных задач, фильтрация по эффективному проекту (фича 005),
/// сортировка, первая страница и снимок. Выбор проекта фичи 004; без смены выбора.
/// </summary>
public sealed class TasksCommandHandler : ICommandHandler
{
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly ITaskListViewStore _viewStore;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly ProjectSelectionService _projectSelectionService;
    private readonly ILogger<TasksCommandHandler> _logger;

    public TasksCommandHandler(
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        ITaskListViewStore viewStore,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        ProjectSelectionService projectSelectionService,
        ILogger<TasksCommandHandler> logger)
    {
        _access = access;
        _apiClient = apiClient;
        _viewStore = viewStore;
        _renderer = renderer;
        _messageSender = messageSender;
        _timeProvider = timeProvider;
        _projectSelectionService = projectSelectionService;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Tasks, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        // per-user lock оборачивает обработчик (UpdateRouter); чтение выбора + формирование отфильтрованного списка
        // выполняются внутри одного _access.ExecuteAsync и согласованы для пользователя.
        var execution = await _access
            .ExecuteAsync(
                context.TelegramUserId,
                (access, token) => LoadTasksAsync(context.TelegramUserId, access, token),
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, MapError(execution.Error), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Загрузка задач не удалась TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                execution.Error.Code);
            return Result.Success();
        }

        var items = execution.Value.Value.Items;
        if (items.Count == 0)
        {
            await _messageSender
                .SendTextAsync(
                    context.TelegramUserId,
                    TasksMessages.EmptyInProject(execution.Value.Value.ProjectName, execution.Value.Value.IsInbox),
                    cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Список задач пуст TelegramUserId={TelegramUserId}",
                context.TelegramUserId);
            return Result.Success();
        }

        var now = _timeProvider.GetUtcNow();
        var draftView = new TaskListView(
            context.TelegramUserId.Value,
            execution.Value.Context.TodoistUserId,
            0,
            0,
            now,
            items,
            execution.Value.Value.ProjectFilterId,
            execution.Value.Value.ProjectName,
            execution.Value.Value.IsInbox);
        var rendered = _renderer.Render(draftView);
        var sent = await _messageSender
            .SendTextWithKeyboardAsync(
                context.TelegramUserId,
                rendered.Text,
                rendered.ButtonRows,
                cancellationToken)
            .ConfigureAwait(false);

        var view = draftView with { MessageId = sent.MessageId };
        var saved = await _viewStore.SaveAsync(view, cancellationToken).ConfigureAwait(false);

        if (saved.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось сохранить снимок списка TelegramUserId={TelegramUserId}",
                context.TelegramUserId);
            await _messageSender
                .TryEditTextWithKeyboardAsync(
                    context.TelegramUserId,
                    sent.MessageId,
                    rendered.Text + "\n\n" + TasksMessages.ViewUnavailable,
                    Array.Empty<IReadOnlyList<TelegramButton>>(),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Список задач показан TelegramUserId={TelegramUserId} TaskCount={TaskCount} Page={Page}",
            context.TelegramUserId,
            items.Count,
            0);
        return Result.Success();
    }

    private async Task<Result<TaskListData>> LoadTasksAsync(
        TelegramUserId telegramUserId,
        TodoistAccessContext access,
        CancellationToken cancellationToken)
    {
        var tasksTask = _apiClient.GetActiveTasksAsync(access.AccessToken, cancellationToken);
        var projectsTask = _apiClient.GetProjectsAsync(access.AccessToken, cancellationToken);
        await Task.WhenAll(tasksTask, projectsTask).ConfigureAwait(false);

        var tasks = await tasksTask.ConfigureAwait(false);
        if (tasks.IsFailure)
        {
            return Result.Failure<TaskListData>(tasks.Error);
        }

        var projects = await projectsTask.ConfigureAwait(false);
        if (projects.IsFailure)
        {
            return Result.Failure<TaskListData>(projects.Error);
        }

        var projectsList = projects.Value;

        // Актуальный выбор пользователя (фича 004, per-user, под тем же per-user lock); не меняется.
        string? selectedProjectId;
        try
        {
            selectedProjectId = await _projectSelectionService
                .GetSelectedProjectIdAsync(telegramUserId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return Result.Failure<TaskListData>(TaskErrors.ListUnavailable);
        }

        var inbox = projectsList.FirstOrDefault(project => project.IsInbox);
        var inboxId = inbox is null || string.IsNullOrWhiteSpace(inbox.Id) ? null : inbox.Id;
        var normalizedSelected = string.IsNullOrWhiteSpace(selectedProjectId) ? null : selectedProjectId.Trim();

        string effectiveProjectId;
        string projectName;
        bool isInbox;

        if (normalizedSelected is null
            || (inboxId is not null && string.Equals(normalizedSelected, inboxId, StringComparison.Ordinal)))
        {
            // Нет выбора / явный Inbox → «Входящие» (фича 004 FR-002/FR-015).
            effectiveProjectId = inboxId ?? string.Empty;
            projectName = ProjectMessages.InboxName;
            isInbox = true;
        }
        else
        {
            // Выбранный проект перепроверяется по актуальному СВОЕМУ списку; иначе ProjectUnavailable, no silent-fallback.
            var match = projectsList.FirstOrDefault(project => string.Equals(project.Id, normalizedSelected, StringComparison.Ordinal));
            if (match is null)
            {
                return Result.Failure<TaskListData>(ProjectErrors.ProjectUnavailable);
            }

            effectiveProjectId = match.Id;
            projectName = match.IsInbox ? ProjectMessages.InboxName : match.Name;
            isInbox = match.IsInbox;
        }

        var projectNames = projectsList
            .Where(project => !string.IsNullOrWhiteSpace(project.Id))
            .GroupBy(project => project.Id, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.First().IsInbox ? ProjectMessages.InboxName : group.First().Name,
                StringComparer.Ordinal);

        // Фильтрация по эффективному проекту ДО сортировки; не расширяет доступ; не показывает частичное.
        var filtered = TaskProjectFilter.FilterByProject(
            tasks.Value,
            projectsList,
            isInbox ? null : effectiveProjectId,
            inboxId);

        var items = _renderer.MapAndSort(filtered, projectNames);

        return Result.Success(new TaskListData(
            items,
            isInbox ? inboxId : effectiveProjectId,
            projectName,
            isInbox));
    }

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

        if (error.Code == ProjectErrors.ProjectUnavailable.Code)
        {
            return ProjectErrors.ProjectUnavailable.Message;
        }

        if (error.Code == TaskErrors.ListUnavailable.Code
            || error.Code == TaskErrors.OperationTimeoutCode)
        {
            return TaskErrors.ListUnavailable.Message;
        }

        return error.Message;
    }

    private sealed record TaskListData(
        IReadOnlyList<TaskListItem> Items,
        string? ProjectFilterId,
        string ProjectName,
        bool IsInbox);
}
