namespace TodoistBot.Application.Todoist.Tasks.Add;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>Срез /add: создание задачи в Inbox Todoist.</summary>
public sealed class AddCommandHandler : ICommandHandler
{
    private readonly TaskContentValidator _validator;
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<AddCommandHandler> _logger;

    public AddCommandHandler(
        TaskContentValidator validator,
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        ITelegramMessageSender messageSender,
        ILogger<AddCommandHandler> logger)
    {
        _validator = validator;
        _access = access;
        _apiClient = apiClient;
        _messageSender = messageSender;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Add, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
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

        var execution = await _access
            .ExecuteAsync(
                context.TelegramUserId,
                (access, token) => _apiClient.CreateTaskAsync(access.AccessToken, validated.Value, token),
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

        if (url is null)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, AddMessages.BuildCreated(title, null), cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            await _messageSender
                .SendTextWithUrlButtonAsync(
                    context.TelegramUserId,
                    AddMessages.BuildCreated(title, url),
                    AddMessages.ButtonText,
                    url,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Задача создана TelegramUserId={TelegramUserId}",
            context.TelegramUserId);
        return Result.Success();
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

        return error.Message;
    }

    private static string? BuildTaskUrl(string? taskId)
        => string.IsNullOrWhiteSpace(taskId)
            ? null
            : $"https://app.todoist.com/app/task/{Uri.EscapeDataString(taskId)}";
}
