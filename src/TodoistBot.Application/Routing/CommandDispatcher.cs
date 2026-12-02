namespace TodoistBot.Application.Routing;

using TodoistBot.Application.Commands.Unknown;
using TodoistBot.Domain.Results;

/// <summary>
/// Диспетчер команд: выбирает первый подходящий срез-обработчик (вертикальный срез).
/// Обработчик-«ловушка» (<c>UnknownMessageHandler</c>) регистрируется последним.
/// </summary>
public sealed class CommandDispatcher
{
    private readonly IReadOnlyList<ICommandHandler> _handlers;

    public CommandDispatcher(IEnumerable<ICommandHandler> handlers)
    {
        _handlers = handlers.ToList();
    }

    public async Task<Result> DispatchAsync(CommandContext context, CancellationToken cancellationToken)
    {
        foreach (var handler in _handlers)
        {
            if (handler.CanHandle(context))
            {
                return await handler.HandleAsync(context, cancellationToken).ConfigureAwait(false);
            }
        }

        return Result.Failure(new Error(
            "command.unhandled",
            $"Команда не распознана. Доступные команды: {UnknownMessages.AvailableCommands}."));
    }
}
