namespace TodoistBot.Application.Commands.Help;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Results;

/// <summary>
/// Срез команды <c>/help</c>: выводит список доступных команд и краткую справку.
/// </summary>
public sealed class HelpCommandHandler : ICommandHandler
{
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<HelpCommandHandler> _logger;

    public HelpCommandHandler(ITelegramMessageSender messageSender, ILogger<HelpCommandHandler> logger)
    {
        _messageSender = messageSender;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Help, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        await _messageSender
            .SendTextAsync(context.TelegramUserId, HelpMessages.BuildHelp(), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation("Выполнена команда /help TelegramUserId={TelegramUserId}", context.TelegramUserId);
        return Result.Success();
    }
}
