namespace TodoistBot.Application.Todoist.Tasks.Add;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>Срез /add: создание задачи в выбранном проекте Todoist (или во «Входящих»). MVP3 + фича 004.</summary>
public sealed class AddCommandHandler : ICommandHandler
{
    private readonly TaskContentValidator _validator;
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly ProjectSelectionService _projectSelection;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TaskListRefresher _refresher;
    private readonly ILogger<AddCommandHandler> _logger;

    public AddCommandHandler(
        TaskContentValidator validator,
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        ProjectSelectionService projectSelection,
        ITelegramMessageSender messageSender,
        TaskListRefresher refresher,
        ILogger<AddCommandHandler> logger)
    {
        _validator = validator;
        _access = access;
        _apiClient = apiClient;
        _projectSelection = projectSelection;
        _messageSender = messageSender;
        _refresher = refresher;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Add, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        // Фича 010: сообщение с командой /add удаляется (best-effort) во всех ветках,
        // чтобы не засорять чат. Ошибка удаления не влияет на сценарий.
        await TryDeleteCommandAsync(context, cancellationToken).ConfigureAwait(false);

        var text = CommandParser.ExtractArguments(context.Text);
        var validated = _validator.Validate(text);

        if (validated.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, validated.Error.Message, cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Команда /add отклонена TelegramUserId={TelegramUserId} Reason={Reason}",
                context.TelegramUserId,
                validated.Error.Code);
            return Result.Success();
        }

        // Целевой проект: актуальный `User.SelectedProjectId`, перепроверка; `ProjectUnavailable`, no silent Inbox. FR-009/010/018.
        var target = await _projectSelection
            .ResolveTargetForCreateAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (target.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, MapError(target.Error), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Создание задачи не начато TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                target.Error.Code);
            return Result.Success();
        }

        var projectId = target.Value.ProjectId; // null => «Входящие», не отправлять project_id
        var projectName = target.Value.ProjectName;
        var isInbox = target.Value.IsInbox;

        var execution = await _access
            .ExecuteAsync(
                context.TelegramUserId,
                (access, token) => _apiClient.CreateTaskAsync(access.AccessToken, validated.Value, projectId, token),
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, MapError(execution.Error), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Создание задачи не удалось TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                execution.Error.Code);
            return Result.Success();
        }

        var task = execution.Value.Value;
        var title = string.IsNullOrWhiteSpace(task.Content) ? validated.Value : task.Content;
        var url = BuildTaskUrl(task.Id);

        // Фича 010: обновить открытый список в том же сообщении (или заменить устаревший).
        var refreshed = await _refresher
            .RefreshLatestAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        // Подтверждение публикуется только если открытого списка не было: иначе новую задачу уже
        // показывает обновлённый список, и отдельное сообщение лишь засоряет чат. FR-011.
        if (!refreshed)
        {
            await SendConfirmationAsync(context, title, url, projectName, isInbox, cancellationToken)
                .ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Задача создана TelegramUserId={TelegramUserId} IsInbox={IsInbox}",
            context.TelegramUserId,
            isInbox);
        return Result.Success();
    }

    private async Task TryDeleteCommandAsync(CommandContext context, CancellationToken cancellationToken)
    {
        if (context.MessageId is not { } messageId)
        {
            return;
        }

        await _messageSender
            .TryDeleteMessageAsync(context.TelegramUserId, (int)messageId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task SendConfirmationAsync(
        CommandContext context,
        string title,
        string? url,
        string projectName,
        bool isInbox,
        CancellationToken cancellationToken)
    {
        if (url is null)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, AddMessages.BuildCreated(title, null, projectName, isInbox), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        await _messageSender
            .SendTextWithUrlButtonAsync(
                context.TelegramUserId,
                AddMessages.BuildCreated(title, url, projectName, isInbox),
                AddMessages.ButtonText,
                url,
                cancellationToken)
            .ConfigureAwait(false);
    }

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
