namespace TodoistBot.Application.Todoist.Projects;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>Обработка inline-callback выбора проекта `td:project:*`. contracts/project-selection.md. Principle II/III/IV/V/VI.</summary>
public sealed class ProjectSelectionCallbackHandler
{
    private readonly ProjectSelectionService _selectionService;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<ProjectSelectionCallbackHandler> _logger;

    public ProjectSelectionCallbackHandler(
        ProjectSelectionService selectionService,
        ITelegramMessageSender messageSender,
        ILogger<ProjectSelectionCallbackHandler> logger)
    {
        _selectionService = selectionService;
        _messageSender = messageSender;
        _logger = logger;
    }

    public static bool CanHandle(string? callbackData) => ProjectCallbackData.IsProject(callbackData);

    public async Task<Result> HandleAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        var data = callback.Data ?? string.Empty;
        var userId = profile.TelegramUserId;

        // Некорректные/устаревшие данные: без изменения состояния.
        if (data.Length > 64)
        {
            await AnswerAsync(callback, ProjectErrors.ProjectCallbackInvalid.Message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        // `td:project:noop`
        if (string.Equals(data, ProjectCallbackData.Noop, StringComparison.Ordinal))
        {
            await AnswerAsync(callback, string.Empty, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        // `td:project:close` (опц.) — не меняет выбор.
        if (string.Equals(data, ProjectCallbackData.Close, StringComparison.Ordinal))
        {
            await AnswerAsync(callback, string.Empty, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        // `td:project:inbox` == сброс / выбор «Входящие»
        if (string.Equals(data, ProjectCallbackData.Inbox, StringComparison.Ordinal)
            || string.Equals(data, ProjectCallbackData.Reset, StringComparison.Ordinal))
        {
            var reset = await _selectionService.ResetProjectAsync(userId, cancellationToken).ConfigureAwait(false);
            if (reset.IsFailure)
            {
                await AnswerAsync(callback, MapError(reset.Error), cancellationToken).ConfigureAwait(false);
                return Result.Success();
            }

            await AnswerAsync(callback, ProjectMessages.ResetConfirmation, cancellationToken).ConfigureAwait(false);
            await _messageSender.SendTextAsync(userId, ProjectMessages.ResetConfirmation, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Выбор проекта сброшен TelegramUserId={TelegramUserId}", userId);
            return Result.Success();
        }

        // `td:project:page:<N>`
        if (ProjectCallbackData.TryParsePage(data, out var page))
        {
            await RenderPageAsync(userId, callback, page, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        // `td:project:select:<projectId>`
        if (ProjectCallbackData.TryParseSelect(data, out var projectId))
        {
            var selected = await _selectionService.SelectProjectAsync(userId, projectId, cancellationToken).ConfigureAwait(false);
            if (selected.IsFailure)
            {
                await AnswerAsync(callback, MapError(selected.Error), cancellationToken).ConfigureAwait(false);
                return Result.Success();
            }

            var name = selected.Value.ProjectName;
            var confirmation = selected.Value.IsInbox
                ? ProjectMessages.ResetConfirmation
                : ProjectMessages.SelectedConfirmation(name);

            await AnswerAsync(callback, confirmation, cancellationToken).ConfigureAwait(false);
            await _messageSender.SendTextAsync(userId, confirmation, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Выбран проект TelegramUserId={TelegramUserId}", userId);
            return Result.Success();
        }

        // `td:project:*` неизвестное
        await AnswerAsync(callback, ProjectErrors.ProjectCallbackInvalid.Message, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task RenderPageAsync(
        Domain.ValueObjects.TelegramUserId userId,
        TelegramCallback callback,
        int page,
        CancellationToken cancellationToken)
    {
        var projects = await _selectionService.LoadProjectsAsync(userId, cancellationToken).ConfigureAwait(false);
        if (projects.IsFailure)
        {
            await AnswerAsync(callback, MapError(projects.Error), cancellationToken).ConfigureAwait(false);
            return;
        }

        var selectedId = await _selectionService.GetSelectedProjectIdAsync(userId, cancellationToken).ConfigureAwait(false);
        var currentValid = selectedId is null
            || projects.Value.Any(p => string.Equals(p.Id, selectedId, StringComparison.Ordinal));

        var view = ProjectListRenderer.Render(projects.Value, selectedId, page, currentValid);

        if (callback.MessageId is { } messageId)
        {
            var edited = await _messageSender
                .TryEditTextWithKeyboardAsync(userId, (int)messageId, view.Text, view.ButtonRows, cancellationToken)
                .ConfigureAwait(false);
            if (edited.IsSuccess)
            {
                await AnswerAsync(callback, string.Empty, cancellationToken).ConfigureAwait(false);
                return;
            }
        }

        await _messageSender.SendTextWithKeyboardAsync(userId, view.Text, view.ButtonRows, cancellationToken).ConfigureAwait(false);
        await AnswerAsync(callback, string.Empty, cancellationToken).ConfigureAwait(false);
    }

    private Task AnswerAsync(TelegramCallback callback, string text, CancellationToken cancellationToken)
        => _messageSender.AnswerCallbackAsync(callback.Id, text, cancellationToken);

    private static string MapError(Error error)
    {
        if (error.Code == TodoistErrors.NotLinked.Code) return ProjectMessages.NotLinked;
        if (error.Code == TodoistErrors.RelinkRequired.Code || error.Code == TodoistErrors.UnauthorizedCode) return ProjectMessages.RelinkRequired;
        if (error.Code == TodoistErrors.RateLimited.Code) return TodoistErrors.RateLimited.Message;
        if (error.Code == TaskErrors.InsufficientScope.Code) return TaskErrors.InsufficientScope.Message;
        if (error.Code == ProjectErrors.ProjectUnavailable.Code) return ProjectErrors.ProjectUnavailable.Message;
        if (error.Code == ProjectErrors.ProjectSaveFailed.Code) return ProjectErrors.ProjectSaveFailed.Message;
        if (error.Code == ProjectErrors.ProjectCallbackInvalid.Code) return ProjectErrors.ProjectCallbackInvalid.Message;
        if (error.Code == ProjectErrors.ProjectListUnavailable.Code) return ProjectErrors.ProjectListUnavailable.Message;
        return ProjectErrors.ProjectListUnavailable.Message;
    }
}
