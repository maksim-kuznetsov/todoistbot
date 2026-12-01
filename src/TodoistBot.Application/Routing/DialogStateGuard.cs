namespace TodoistBot.Application.Routing;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;

/// <summary>
/// Перехват ожидающих состояний FSM: напоминания, отмена по команде, сброс неожиданных состояний.
/// Возвращает <c>null</c>, если обработку нужно продолжить обычным диспетчером.
/// </summary>
public sealed class DialogStateGuard
{
    private static readonly HashSet<string> KnownCommands = new(StringComparer.Ordinal)
    {
        BotCommands.Start,
        BotCommands.Help,
        BotCommands.Link,
        BotCommands.Status,
        BotCommands.Unlink,
        BotCommands.Add,
        BotCommands.Tasks,
    };

    private readonly ITodoistAuthorizationRequestRepository _requestRepository;
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly IUserRepository _userRepository;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<DialogStateGuard> _logger;

    public DialogStateGuard(
        ITodoistAuthorizationRequestRepository requestRepository,
        ITodoistBindingRepository bindingRepository,
        IUserRepository userRepository,
        ITelegramMessageSender messageSender,
        ILogger<DialogStateGuard> logger)
    {
        _requestRepository = requestRepository;
        _bindingRepository = bindingRepository;
        _userRepository = userRepository;
        _messageSender = messageSender;
        _logger = logger;
    }

    public async Task<Result?> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        if (context.User.State == DialogState.None)
        {
            if (context.Command == BotCommands.Cancel)
            {
                await SendAsync(context, DialogStateGuardMessages.NothingToCancel, cancellationToken)
                    .ConfigureAwait(false);
                return Result.Success();
            }

            return null;
        }

        return context.User.State switch
        {
            DialogState.AwaitingTodoistAuthorization => await HandleAuthorizationAsync(context, cancellationToken)
                .ConfigureAwait(false),
            DialogState.AwaitingUnlinkConfirmation => await HandleUnlinkAsync(context, cancellationToken)
                .ConfigureAwait(false),
            _ => await HandleUnexpectedAsync(context, cancellationToken).ConfigureAwait(false),
        };
    }

    private async Task<Result?> HandleAuthorizationAsync(
        CommandContext context,
        CancellationToken cancellationToken)
    {
        if (context.Command is null)
        {
            await SendAsync(context, DialogStateGuardMessages.AuthorizationReminder, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        if (context.Command == BotCommands.Link)
        {
            return null;
        }

        if (context.Command == BotCommands.Cancel)
        {
            await _requestRepository.DeleteForUserAsync(context.User.Id, cancellationToken).ConfigureAwait(false);
            await ResetStateAsync(context, cancellationToken).ConfigureAwait(false);
            await SendAsync(context, DialogStateGuardMessages.AuthorizationCancelled, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        if (KnownCommands.Contains(context.Command))
        {
            await _requestRepository.DeleteForUserAsync(context.User.Id, cancellationToken).ConfigureAwait(false);
            await ResetStateAsync(context, cancellationToken).ConfigureAwait(false);
            await SendAsync(
                    context,
                    DialogStateGuardMessages.AuthorizationCancelledByCommand,
                    cancellationToken)
                .ConfigureAwait(false);

            _logger.LogInformation(
                "Ожидание авторизации Todoist отменено командой TelegramUserId={TelegramUserId} Command={Command}",
                context.TelegramUserId,
                context.Command);
            return null;
        }

        await SendAsync(context, DialogStateGuardMessages.AuthorizationReminder, cancellationToken)
            .ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<Result?> HandleUnlinkAsync(
        CommandContext context,
        CancellationToken cancellationToken)
    {
        if (context.Command is null)
        {
            await SendAsync(context, DialogStateGuardMessages.UnlinkReminder, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        if (context.Command == BotCommands.Cancel)
        {
            await ClearUnlinkConfirmationAsync(context, cancellationToken).ConfigureAwait(false);
            await ResetStateAsync(context, cancellationToken).ConfigureAwait(false);
            await SendAsync(context, DialogStateGuardMessages.UnlinkCancelled, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        if (KnownCommands.Contains(context.Command))
        {
            await ClearUnlinkConfirmationAsync(context, cancellationToken).ConfigureAwait(false);
            await ResetStateAsync(context, cancellationToken).ConfigureAwait(false);
            return null;
        }

        await SendAsync(context, DialogStateGuardMessages.UnlinkReminder, cancellationToken)
            .ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<Result?> HandleUnexpectedAsync(
        CommandContext context,
        CancellationToken cancellationToken)
    {
        var unexpectedState = context.User.State;
        await ResetStateAsync(context, cancellationToken).ConfigureAwait(false);
        await SendAsync(context, DialogStateGuardMessages.UnexpectedStateReset, cancellationToken)
            .ConfigureAwait(false);

        _logger.LogWarning(
            "Сброшено неожиданное состояние диалога TelegramUserId={TelegramUserId} State={State}",
            context.TelegramUserId,
            unexpectedState);

        return context.Command is null ? Result.Success() : null;
    }

    private async Task ResetStateAsync(CommandContext context, CancellationToken cancellationToken)
    {
        context.User.State = DialogState.None;
        await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task ClearUnlinkConfirmationAsync(
        CommandContext context,
        CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            return;
        }

        binding.UnlinkRequestTokenHash = null;
        binding.UnlinkRequestExpiresAtUtc = null;
        binding.Version++;
        await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private Task SendAsync(CommandContext context, string text, CancellationToken cancellationToken)
        => _messageSender.SendTextAsync(context.TelegramUserId, text, cancellationToken);
}