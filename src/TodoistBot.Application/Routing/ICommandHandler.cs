namespace TodoistBot.Application.Routing;

using TodoistBot.Domain.Results;

/// <summary>
/// Обработчик вертикального среза: одна команда или тип ввода.
/// </summary>
public interface ICommandHandler
{
    /// <summary>Может ли обработчик обработать данный контекст.</summary>
    bool CanHandle(CommandContext context);

    /// <summary>Обработать контекст и вернуть результат.</summary>
    Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken);
}
