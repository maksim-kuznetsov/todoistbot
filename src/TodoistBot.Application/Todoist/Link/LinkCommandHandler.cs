namespace TodoistBot.Application.Todoist.Link;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Results;

/// <summary>Срез команды <c>/link</c>.</summary>
public sealed class LinkCommandHandler : ICommandHandler
{
    private readonly StartTodoistAuthorizationService _authorizationService;
    private readonly ILogger<LinkCommandHandler> _logger;

    public LinkCommandHandler(
        StartTodoistAuthorizationService authorizationService,
        ILogger<LinkCommandHandler> logger)
    {
        _authorizationService = authorizationService;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Link, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var result = await _authorizationService
            .StartAsync(context, cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Выполнена команда /link TelegramUserId={TelegramUserId} Success={Success}",
            context.TelegramUserId,
            result.IsSuccess);

        return result;
    }
}