namespace TodoistBot.Application.Routing;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Users;
using TodoistBot.Domain.Results;

/// <summary>
/// Роутер входящих апдейтов. Порядок обработки: взять блокировку по
/// <see cref="Abstractions.TelegramUserProfile.TelegramUserId"/>, обеспечить регистрацию
/// пользователя, обработать ожидающее состояние и направить в срез.
/// </summary>
public sealed class UpdateRouter : IBotUpdateRouter
{
    private readonly ITelegramUserLock _userLock;
    private readonly UserRegistrationService _registrationService;
    private readonly DialogStateGuard _stateGuard;
    private readonly CommandDispatcher _commandDispatcher;
    private readonly CallbackDispatcher _callbackDispatcher;
    private readonly ILogger<UpdateRouter> _logger;

    public UpdateRouter(
        ITelegramUserLock userLock,
        UserRegistrationService registrationService,
        DialogStateGuard stateGuard,
        CommandDispatcher commandDispatcher,
        CallbackDispatcher callbackDispatcher,
        ILogger<UpdateRouter> logger)
    {
        _userLock = userLock;
        _registrationService = registrationService;
        _stateGuard = stateGuard;
        _commandDispatcher = commandDispatcher;
        _callbackDispatcher = callbackDispatcher;
        _logger = logger;
    }

    public async Task<Result> RouteMessageAsync(
        TelegramUserProfile profile,
        string? text,
        long? messageId,
        CancellationToken cancellationToken)
    {
        // Логируем только команду (или её отсутствие) и идентификатор — без содержимого сообщения.
        _logger.LogInformation(
            "Входящее сообщение TelegramUserId={TelegramUserId} Command={Command}",
            profile.TelegramUserId,
            CommandParser.ExtractCommand(text) ?? "(текст)");

        await using var handle = await _userLock.AcquireAsync(profile.TelegramUserId, cancellationToken).ConfigureAwait(false);

        var user = await _registrationService
            .GetOrCreateOrUpdateAsync(profile, cancellationToken)
            .ConfigureAwait(false);

        var context = new CommandContext(profile.TelegramUserId, text, user, messageId);
        var guardResult = await _stateGuard
            .HandleAsync(context, cancellationToken)
            .ConfigureAwait(false);

        if (guardResult is not null)
        {
            return guardResult;
        }

        return await _commandDispatcher.DispatchAsync(context, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result> RouteCallbackAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Входящий callback TelegramUserId={TelegramUserId}",
            profile.TelegramUserId);

        await using var handle = await _userLock.AcquireAsync(profile.TelegramUserId, cancellationToken).ConfigureAwait(false);

        await _registrationService
            .GetOrCreateOrUpdateAsync(profile, cancellationToken)
            .ConfigureAwait(false);

        return await _callbackDispatcher
            .DispatchAsync(profile, callback, cancellationToken)
            .ConfigureAwait(false);
    }
}