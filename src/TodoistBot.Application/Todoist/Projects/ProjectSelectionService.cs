namespace TodoistBot.Application.Todoist.Projects;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Выбор проекта Todoist per-user. Источник правды по проектам — Todoist; список не сохраняется в БД.
/// Хранит <c>User.SelectedProjectId</c>; <c>null</c>=«Входящие». Перепроверяет принадлежность/существование.
/// data-model.md, contracts/project-selection.md, contracts/todoist-projects-api.md. Principle II/III/V/VI.
/// </summary>
public sealed class ProjectSelectionService
{
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly IUserRepository _userRepository;
    private readonly ILogger<ProjectSelectionService> _logger;

    public ProjectSelectionService(
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        IUserRepository userRepository,
        ILogger<ProjectSelectionService> logger)
    {
        _access = access;
        _apiClient = apiClient;
        _userRepository = userRepository;
        _logger = logger;
    }

    /// <summary>Актуальный список своих проектов Todoist. <c>Result</c>, без частичного списка.</summary>
    public async Task<Result<IReadOnlyList<TodoistProject>>> LoadProjectsAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var execution = await _access
            .ExecuteAsync(
                telegramUserId,
                (access, token) => _apiClient.GetProjectsAsync(access.AccessToken, token),
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            return Result.Failure<IReadOnlyList<TodoistProject>>(MapListError(execution.Error));
        }

        return Result.Success<IReadOnlyList<TodoistProject>>(execution.Value.Value);
    }

    /// <summary>Эффективный выбор + актуальность. data-model.md <c>ProjectSelection</c>.</summary>
    public async Task<Result<ProjectSelection>> GetSelectionAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var projectsResult = await LoadProjectsAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        if (projectsResult.IsFailure)
        {
            return Result.Failure<ProjectSelection>(projectsResult.Error);
        }

        var projects = projectsResult.Value;
        var inbox = FindInbox(projects);
        var inboxId = inbox?.Id ?? string.Empty;

        var user = await _userRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        var selectedId = Normalize(user?.SelectedProjectId);

        // Явный выбор «Входящие» (id Inbox) эквивалентен отсутствию выбора.
        if (selectedId is null
            || (inboxId.Length > 0 && string.Equals(selectedId, inboxId, StringComparison.Ordinal)))
        {
            return Result.Success(new ProjectSelection(
                SelectedProjectId: null,
                ProjectId: inboxId,
                ProjectName: ProjectMessages.InboxName,
                IsInbox: true,
                IsValid: true));
        }

        var match = projects.FirstOrDefault(p => string.Equals(p.Id, selectedId, StringComparison.Ordinal));
        if (match is null)
        {
            // Сохранённый id не найден: не silent Inbox, не чужой; FR-018/FR-020.
            return Result.Success(new ProjectSelection(
                SelectedProjectId: selectedId,
                ProjectId: string.Empty,
                ProjectName: string.Empty,
                IsInbox: false,
                IsValid: false));
        }

        return Result.Success(new ProjectSelection(
            SelectedProjectId: selectedId,
            ProjectId: match.Id,
            ProjectName: match.Name,
            IsInbox: match.IsInbox,
            IsValid: true));
    }

    /// <summary>Целевой проект для создания задачи; `ProjectUnavailable`, no silent Inbox; FR-009/010/018.</summary>
    public async Task<Result<ProjectTarget>> ResolveTargetForCreateAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return Result.Failure<ProjectTarget>(TodoistErrors.NotLinked);
        }

        var selectedId = Normalize(user.SelectedProjectId);

        // Без выбора / «Входящие»: Inbox, не требуем GET /projects; FR-010. project_id не отправляется.
        if (selectedId is null)
        {
            return Result.Success(new ProjectTarget(
                ProjectId: null,
                ProjectName: ProjectMessages.InboxName));
        }

        // Выбранный проект: перепроверка актуальности/принадлежности; `ProjectUnavailable`, no silent Inbox; FR-018.
        var projectsResult = await LoadProjectsAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        if (projectsResult.IsFailure)
        {
            return Result.Failure<ProjectTarget>(projectsResult.Error);
        }

        var projects = projectsResult.Value;
        var inbox = FindInbox(projects);

        // Явный id «Входящие» эквивалентен отсутствию выбора.
        if (inbox is not null && string.Equals(selectedId, inbox.Id, StringComparison.Ordinal))
        {
            return Result.Success(new ProjectTarget(
                ProjectId: null,
                ProjectName: ProjectMessages.InboxName));
        }

        var match = projects.FirstOrDefault(p => string.Equals(p.Id, selectedId, StringComparison.Ordinal));
        if (match is null)
        {
            return Result.Failure<ProjectTarget>(ProjectErrors.ProjectUnavailable);
        }

        return Result.Success(new ProjectTarget(
            ProjectId: match.Id,
            ProjectName: match.Name));
    }

    /// <summary>Выбрать проект; сохраняет id только если он есть в актуальном своём списке. FR-005/008/021.</summary>
    public async Task<Result<ProjectSelection>> SelectProjectAsync(
        TelegramUserId telegramUserId,
        string projectId,
        CancellationToken cancellationToken)
    {
        if (!ProjectCallbackData.IsValidProjectId(projectId))
        {
            return Result.Failure<ProjectSelection>(ProjectErrors.ProjectCallbackInvalid);
        }

        var projectsResult = await LoadProjectsAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        if (projectsResult.IsFailure)
        {
            return Result.Failure<ProjectSelection>(projectsResult.Error);
        }

        var projects = projectsResult.Value;
        var match = projects.FirstOrDefault(p => string.Equals(p.Id, projectId, StringComparison.Ordinal));
        if (match is null)
        {
            return Result.Failure<ProjectSelection>(ProjectErrors.ProjectUnavailable);
        }

        // Явный выбор «Входящие» == отсутствие выбора.
        if (match.IsInbox)
        {
            return await ResetProjectAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        }

        return await SaveSelectionAsync(telegramUserId, match.Id, match.Name, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Сбросить выбор → `SelectedProjectId=null`; «Входящие»; FR-015/016.</summary>
    public async Task<Result<ProjectSelection>> ResetProjectAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return Result.Failure<ProjectSelection>(TodoistErrors.NotLinked);
        }

        var previous = user.SelectedProjectId;
        user.SelectedProjectId = null;
        try
        {
            await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            // Откатываем значение: иначе изменённая сущность останется в ChangeTracker и
            // следующий SaveChanges молча сохранит незапланированный сброс выбора.
            user.SelectedProjectId = previous;
            _logger.LogError(
                exception,
                "Не удалось сохранить сброс выбора проекта TelegramUserId={TelegramUserId}",
                telegramUserId);
            return Result.Failure<ProjectSelection>(ProjectErrors.ProjectSaveFailed);
        }

        // Для подтверждения нужно имя «Входящие»; не обязательно перезапрашивать список.
        var inboxId = await TryGetInboxIdAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        return Result.Success(new ProjectSelection(
            SelectedProjectId: null,
            ProjectId: inboxId ?? string.Empty,
            ProjectName: ProjectMessages.InboxName,
            IsInbox: true,
            IsValid: true));
    }

    /// <summary>Очистить выбор (например при успешной отвязке). research R9; FR-024 + V.</summary>
    public async Task<Result> ClearSelectionAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
    {
        var user = await _userRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return Result.Success();
        }

        if (user.SelectedProjectId is null)
        {
            return Result.Success();
        }

        var previous = user.SelectedProjectId;
        user.SelectedProjectId = null;
        try
        {
            await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            user.SelectedProjectId = previous;
            _logger.LogError(
                exception,
                "Не удалось очистить выбранный проект TelegramUserId={TelegramUserId}",
                telegramUserId);
            return Result.Failure(ProjectErrors.ProjectSaveFailed);
        }

        return Result.Success();
    }

    /// <summary>Текущий User.SelectedProjectId (нормализованный). data-model.md User.SelectedProjectId.</summary>
    public async Task<string?> GetSelectedProjectIdAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByTelegramUserIdAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        return Normalize(user?.SelectedProjectId);
    }

    private async Task<Result<ProjectSelection>> SaveSelectionAsync(
        TelegramUserId telegramUserId,
        string projectId,
        string projectName,
        CancellationToken cancellationToken)
    {
        var user = await _userRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (user is null)
        {
            return Result.Failure<ProjectSelection>(TodoistErrors.NotLinked);
        }

        var previous = user.SelectedProjectId;
        user.SelectedProjectId = projectId;
        try
        {
            await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            user.SelectedProjectId = previous;
            _logger.LogError(
                exception,
                "Не удалось сохранить выбранный проект TelegramUserId={TelegramUserId}",
                telegramUserId);
            return Result.Failure<ProjectSelection>(ProjectErrors.ProjectSaveFailed);
        }

        return Result.Success(new ProjectSelection(
            SelectedProjectId: projectId,
            ProjectId: projectId,
            ProjectName: projectName,
            IsInbox: false,
            IsValid: true));
    }

    private async Task<string?> TryGetInboxIdAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
    {
        var projects = await LoadProjectsAsync(telegramUserId, cancellationToken).ConfigureAwait(false);
        return projects.IsSuccess ? FindInbox(projects.Value)?.Id : null;
    }

    private static TodoistProject? FindInbox(IReadOnlyList<TodoistProject> projects)
        => projects.FirstOrDefault(p => p.IsInbox);

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Error MapListError(Error error)
    {
        // Нет привязки / повторная привязка / лимит / scope сохраняем; прочее загрузки — ProjectListUnavailable.
        if (error.Code == TodoistErrors.NotLinked.Code
            || error.Code == TodoistErrors.RelinkRequired.Code
            || error.Code == TodoistErrors.UnauthorizedCode
            || error.Code == TodoistErrors.RateLimited.Code
            || error.Code == TaskErrors.InsufficientScope.Code
            || error.Code == TaskErrors.OperationTimeoutCode)
        {
            return error;
        }

        return ProjectErrors.ProjectListUnavailable;
    }
}
