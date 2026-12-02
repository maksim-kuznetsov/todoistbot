namespace TodoistBot.Application.Todoist.Tasks.Common;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Снимок списка задач эффективного проекта: уже подготовленные элементы (дерево + порядок) и
/// информация о показанном проекте. Не источник истины; сам снимок хранится отдельно.
/// </summary>
public sealed record TaskListSnapshot(
    IReadOnlyList<TaskListItem> Items,
    string? ProjectFilterId,
    string ProjectName,
    bool IsInbox);

/// <summary>
/// Общая загрузка списка задач: активные задачи + проекты, определение эффективного проекта
/// (фича 004), фильтрация по проекту (фича 005) и построение дерева/порядка (фичи 006–008).
/// Используется командой /tasks и кнопкой «Обновить» (фича 009). Не расширяет доступ;
/// собственной копии задач не сохраняет.
/// </summary>
public sealed class TaskListLoader
{
    private readonly ITodoistApiClient _apiClient;
    private readonly TaskListRenderer _renderer;
    private readonly ProjectSelectionService _projectSelectionService;
    private readonly ILogger<TaskListLoader> _logger;

    public TaskListLoader(
        ITodoistApiClient apiClient,
        TaskListRenderer renderer,
        ProjectSelectionService projectSelectionService,
        ILogger<TaskListLoader> logger)
    {
        _apiClient = apiClient;
        _renderer = renderer;
        _projectSelectionService = projectSelectionService;
        _logger = logger;
    }

    public async Task<Result<TaskListSnapshot>> LoadAsync(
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
            return Result.Failure<TaskListSnapshot>(tasks.Error);
        }

        var projects = await projectsTask.ConfigureAwait(false);
        if (projects.IsFailure)
        {
            return Result.Failure<TaskListSnapshot>(projects.Error);
        }

        var projectsList = projects.Value;

        // Актуальный выбор пользователя (фича 004); при ошибке чтения — понятный отказ, без частичного списка.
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
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "Не удалось прочитать выбранный проект TelegramUserId={TelegramUserId}",
                telegramUserId);
            return Result.Failure<TaskListSnapshot>(TaskErrors.ListUnavailable);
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
            // Выбранный проект перепроверяется по актуальному СВОЕМУ списку; иначе ProjectUnavailable, без silent-fallback.
            var match = projectsList.FirstOrDefault(project => string.Equals(project.Id, normalizedSelected, StringComparison.Ordinal));
            if (match is null)
            {
                return Result.Failure<TaskListSnapshot>(ProjectErrors.ProjectUnavailable);
            }

            effectiveProjectId = match.Id;
            projectName = match.IsInbox ? ProjectMessages.InboxName : match.Name;
            isInbox = match.IsInbox;
        }

        // Фильтрация по эффективному проекту ДО сортировки; не расширяет доступ; не показывает частичное.
        var filtered = TaskProjectFilter.FilterByProject(
            tasks.Value,
            projectsList,
            isInbox ? null : effectiveProjectId,
            inboxId);

        var items = _renderer.MapAndSort(filtered);

        return Result.Success(new TaskListSnapshot(
            items,
            isInbox ? inboxId : effectiveProjectId,
            projectName,
            isInbox));
    }
}
