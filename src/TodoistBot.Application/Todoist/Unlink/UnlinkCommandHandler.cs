namespace TodoistBot.Application.Todoist.Unlink;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;

/// <summary>Срез команды <c>/unlink</c>: запрос подтверждения отвязки.</summary>
public sealed class UnlinkCommandHandler : ICommandHandler
{
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TodoistOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UnlinkCommandHandler> _logger;

    public UnlinkCommandHandler(
        ITodoistBindingRepository bindingRepository,
        ITelegramMessageSender messageSender,
        IOptions<TodoistOptions> options,
        TimeProvider timeProvider,
        ILogger<UnlinkCommandHandler> logger)
    {
        _bindingRepository = bindingRepository;
        _messageSender = messageSender;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Unlink, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, UnlinkMessages.NotLinked, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        var token = SecureToken.CreateConfirmationToken();
        binding.UnlinkRequestTokenHash = SecureToken.Hash(token);
        binding.UnlinkRequestExpiresAtUtc = _timeProvider
            .GetUtcNow()
            .AddMinutes(_options.UnlinkConfirmationLifetimeMinutes);
        binding.Version++;

        context.User.State = DialogState.AwaitingUnlinkConfirmation;
        await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var buttons = new[]
        {
            new TelegramButton(UnlinkMessages.ButtonConfirm, UnlinkCallbackData.BuildConfirm(token)),
            new TelegramButton(UnlinkMessages.ButtonCancel, UnlinkCallbackData.BuildCancel(token)),
        };

        try
        {
            await _messageSender
                .SendTextWithCallbackButtonsAsync(
                    context.TelegramUserId,
                    UnlinkMessages.BuildConfirm(binding.DisplayName),
                    buttons,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Кнопки не дошли: откатываем ожидание и одноразовый токен, иначе пользователь
            // «застрянет» в AwaitingUnlinkConfirmation без кнопок.
            _logger.LogWarning(
                exception,
                "Не удалось отправить подтверждение отвязки TelegramUserId={TelegramUserId}",
                context.TelegramUserId);

            binding.UnlinkRequestTokenHash = null;
            binding.UnlinkRequestExpiresAtUtc = null;
            binding.Version++;
            context.User.State = DialogState.None;
            await _bindingRepository.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        _logger.LogInformation(
            "Запрошено подтверждение отвязки Todoist TelegramUserId={TelegramUserId}",
            context.TelegramUserId);

        return Result.Success();
    }
}