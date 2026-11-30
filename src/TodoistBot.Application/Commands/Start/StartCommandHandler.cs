namespace TodoistBot.Application.Commands.Start;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Results;

/// <summary>
/// Срез команды <c>/start</c>: приветствует пользователя по имени, сообщает о непривязанном
/// аккаунте Todoist. Регистрация пользователя выполнена роутером до вызова среза.
/// </summary>
public sealed class StartCommandHandler : ICommandHandler
{
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<StartCommandHandler> _logger;

    public StartCommandHandler(ITelegramMessageSender messageSender, ILogger<StartCommandHandler> logger)
    {
        _messageSender = messageSender;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Start, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var displayName = StartMessages.ResolveDisplayName(context.User.FirstName);
        await _messageSender
            .SendTextAsync(context.TelegramUserId, StartMessages.BuildWelcome(displayName), cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation("Выполнена команда /start TelegramUserId={TelegramUserId}", context.TelegramUserId);
        return Result.Success();
    }
}
