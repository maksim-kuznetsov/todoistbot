namespace TodoistBot.Application.Commands.Unknown;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Results;

/// <summary>
/// Срез-«ловушка»: обрабатывает неизвестные команды, произвольный текст и сообщения без
/// текста (вложения), отвечая понятным сообщением без ошибок (FR-007). Регистрируется последним.
/// </summary>
public sealed class UnknownMessageHandler : ICommandHandler
{
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<UnknownMessageHandler> _logger;

    public UnknownMessageHandler(ITelegramMessageSender messageSender, ILogger<UnknownMessageHandler> logger)
    {
        _messageSender = messageSender;
        _logger = logger;
    }

    // Ловушка: подходит для любого контекста, до которого не дошли предыдущие обработчики.
    public bool CanHandle(CommandContext context) => true;

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var text = BuildResponse(context);

        await _messageSender
            .SendTextAsync(context.TelegramUserId, text, cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Нераспознанный ввод TelegramUserId={TelegramUserId}",
            context.TelegramUserId);

        return Result.Failure(new Error("input.unhandled", text));
    }

    private static string BuildResponse(CommandContext context)
    {
        if (context.Command is { } command)
        {
            return UnknownMessages.BuildUnknownCommand(command);
        }

        return string.IsNullOrWhiteSpace(context.Text)
            ? UnknownMessages.UnsupportedContent
            : UnknownMessages.UnknownText;
    }
}
