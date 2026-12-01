namespace TodoistBot.Application.Todoist.Projects;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>Срез /project: открыть выбор проекта Todoist. contracts/project-selection.md. Principle I/II/V/VI.</summary>
public sealed class ProjectCommandHandler : ICommandHandler
{
    private readonly ProjectSelectionService _selectionService;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<ProjectCommandHandler> _logger;

    public ProjectCommandHandler(
        ProjectSelectionService selectionService,
        ITelegramMessageSender messageSender,
        ILogger<ProjectCommandHandler> logger)
    {
        _selectionService = selectionService;
        _messageSender = messageSender;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Project, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var projects = await _selectionService.LoadProjectsAsync(context.TelegramUserId, cancellationToken).ConfigureAwait(false);
        if (projects.IsFailure)
        {
            await SendErrorAsync(context.TelegramUserId, projects.Error, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var selectedId = await _selectionService.GetSelectedProjectIdAsync(context.TelegramUserId, cancellationToken).ConfigureAwait(false);
        var currentValid = selectedId is null
            || projects.Value.Any(p => string.Equals(p.Id, selectedId, StringComparison.Ordinal));

        var view = ProjectListRenderer.Render(projects.Value, selectedId, page: 1, currentValid);
        await _messageSender
            .SendTextWithKeyboardAsync(context.TelegramUserId, view.Text, view.ButtonRows, cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Открыт выбор проекта TelegramUserId={TelegramUserId} Projects={Count}",
            context.TelegramUserId,
            projects.Value.Count);
        return Result.Success();
    }

    private async Task SendErrorAsync(TelegramUserId userId, Error error, CancellationToken cancellationToken)
    {
        var message = error.Code == TodoistErrors.NotLinked.Code
            ? ProjectMessages.NotLinked
            : error.Code == TodoistErrors.RelinkRequired.Code || error.Code == TodoistErrors.UnauthorizedCode
                ? ProjectMessages.RelinkRequired
                : error.Code == TodoistErrors.RateLimited.Code
                    ? TodoistErrors.RateLimited.Message
                    : error.Code == TaskErrors.InsufficientScope.Code
                        ? TaskErrors.InsufficientScope.Message
                        : ProjectErrors.ProjectListUnavailable.Message;

        await _messageSender.SendTextAsync(userId, message, cancellationToken).ConfigureAwait(false);
    }
}
