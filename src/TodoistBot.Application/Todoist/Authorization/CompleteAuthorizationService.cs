namespace TodoistBot.Application.Todoist.Authorization;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Завершение OAuth2-привязки: потребление state, обмен кода, сохранение зашифрованной привязки.
/// </summary>
public sealed class CompleteAuthorizationService
{
    private readonly ITodoistAuthorizationRequestRepository _requestRepository;
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly IUserRepository _userRepository;
    private readonly ITodoistOAuthClient _oAuthClient;
    private readonly ITodoistApiClient _apiClient;
    private readonly ITodoistTokenProtector _tokenProtector;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ITelegramUserLock _userLock;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CompleteAuthorizationService> _logger;

    public CompleteAuthorizationService(
        ITodoistAuthorizationRequestRepository requestRepository,
        ITodoistBindingRepository bindingRepository,
        IUserRepository userRepository,
        ITodoistOAuthClient oAuthClient,
        ITodoistApiClient apiClient,
        ITodoistTokenProtector tokenProtector,
        ITelegramMessageSender messageSender,
        ITelegramUserLock userLock,
        TimeProvider timeProvider,
        ILogger<CompleteAuthorizationService> logger)
    {
        _requestRepository = requestRepository;
        _bindingRepository = bindingRepository;
        _userRepository = userRepository;
        _oAuthClient = oAuthClient;
        _apiClient = apiClient;
        _tokenProtector = tokenProtector;
        _messageSender = messageSender;
        _userLock = userLock;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result> CompleteAsync(
        string? state,
        string? code,
        string? error,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(state))
        {
            return Result.Failure(TodoistErrors.StateInvalid);
        }

        var now = _timeProvider.GetUtcNow();
        var stateHash = SecureToken.Hash(state);
        var pending = await _requestRepository
            .GetByStateHashAsync(stateHash, cancellationToken)
            .ConfigureAwait(false);

        if (pending is null)
        {
            return Result.Failure(TodoistErrors.StateInvalid);
        }

        var telegramUserId = TelegramUserId.From(pending.User.TelegramUserId);
        await using var handle = await _userLock
            .AcquireAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (pending.ExpiresAtUtc <= now)
        {
            // Срок state истёк: чистим просроченные запросы, сбрасываем ожидание и уведомляем —
            // иначе бот продолжал бы напоминать о завершении авторизации, а callback не сработал бы.
            await _requestRepository.DeleteExpiredAsync(now, cancellationToken).ConfigureAwait(false);
            await ResetStateAsync(pending, cancellationToken).ConfigureAwait(false);
            await NotifyAsync(telegramUserId, TodoistErrors.StateInvalid.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Failure(TodoistErrors.StateInvalid);
        }

        var consumed = await _requestRepository
            .TryConsumeAsync(stateHash, now, cancellationToken)
            .ConfigureAwait(false);

        if (!consumed)
        {
            return Result.Failure(TodoistErrors.StateInvalid);
        }

        try
        {
            return await ProcessConsumedAsync(pending, telegramUserId, error, code, now, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // State уже потреблён, поэтому исключение не должно оставлять пользователя в
            // AwaitingTodoistAuthorization без уведомления. Снимаем состояние не отменяемым токеном.
            _logger.LogError(
                exception,
                "Ошибка завершения привязки Todoist TelegramUserId={TelegramUserId}",
                telegramUserId);

            await ResetStateAsync(pending, CancellationToken.None).ConfigureAwait(false);
            await NotifyAsync(telegramUserId, TodoistErrors.ExchangeFailed.Message, CancellationToken.None)
                .ConfigureAwait(false);

            return Result.Failure(TodoistErrors.ExchangeFailed);
        }
    }

    private async Task<Result> ProcessConsumedAsync(
        TodoistAuthorizationRequest pending,
        TelegramUserId telegramUserId,
        string? error,
        string? code,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(error))
        {
            await ResetStateAsync(pending, cancellationToken).ConfigureAwait(false);

            var failure = string.Equals(error, "access_denied", StringComparison.Ordinal)
                ? TodoistErrors.AccessDenied
                : TodoistErrors.ExchangeFailed;

            await NotifyAsync(telegramUserId, failure.Message, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation(
                "Авторизация Todoist отклонена TelegramUserId={TelegramUserId} Error={Error}",
                telegramUserId,
                error);
            return Result.Failure(failure);
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            await ResetStateAsync(pending, cancellationToken).ConfigureAwait(false);
            await NotifyAsync(telegramUserId, TodoistErrors.ExchangeFailed.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Failure(TodoistErrors.ExchangeFailed);
        }

        var tokens = await _oAuthClient
            .ExchangeCodeAsync(code, cancellationToken)
            .ConfigureAwait(false);

        if (tokens.IsFailure)
        {
            await ResetStateAsync(pending, cancellationToken).ConfigureAwait(false);
            await NotifyAsync(telegramUserId, tokens.Error.Message, cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Не удалось обменять код Todoist TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                telegramUserId,
                tokens.Error.Code);
            return Result.Failure(tokens.Error);
        }

        var account = await _apiClient
            .GetCurrentUserAsync(tokens.Value.AccessToken, cancellationToken)
            .ConfigureAwait(false);

        if (account.IsFailure)
        {
            await ResetStateAsync(pending, cancellationToken).ConfigureAwait(false);
            await NotifyAsync(telegramUserId, account.Error.Message, cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Не удалось получить профиль Todoist TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                telegramUserId,
                account.Error.Code);
            return Result.Failure(account.Error);
        }

        var binding = await _bindingRepository
            .GetByUserIdAsync(pending.UserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding?.Status == TodoistBindingStatus.Active)
        {
            await ResetStateAsync(pending, cancellationToken).ConfigureAwait(false);
            await NotifyAsync(telegramUserId, TodoistErrors.AlreadyLinked.Message, cancellationToken)
                .ConfigureAwait(false);
            return Result.Failure(TodoistErrors.AlreadyLinked);
        }

        if (binding is null)
        {
            binding = new TodoistBinding { UserId = pending.UserId };
            _bindingRepository.Add(binding);
        }

        binding.TodoistUserId = account.Value.Id;
        binding.DisplayName = account.Value.DisplayName;
        binding.AccessTokenProtected = _tokenProtector.ProtectAccess(tokens.Value.AccessToken);
        binding.RefreshTokenProtected = string.IsNullOrWhiteSpace(tokens.Value.RefreshToken)
            ? string.Empty
            : _tokenProtector.ProtectRefresh(tokens.Value.RefreshToken);

        if (string.IsNullOrWhiteSpace(tokens.Value.RefreshToken))
        {
            _logger.LogWarning(
                "Todoist не выдал refresh token: автопродление недоступно TelegramUserId={TelegramUserId}",
                telegramUserId);
        }
        binding.AccessTokenExpiresAtUtc = tokens.Value.ExpiresAtUtc;
        binding.GrantedScopes = tokens.Value.Scope;
        binding.LinkedAtUtc = now;
        binding.LastValidatedAtUtc = now;
        binding.Status = TodoistBindingStatus.Active;
        binding.UnlinkRequestTokenHash = null;
        binding.UnlinkRequestExpiresAtUtc = null;
        binding.Version++;

        pending.User.State = DialogState.None;
        await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await NotifyAsync(
                telegramUserId,
                AuthorizationMessages.BuildSuccess(account.Value.DisplayName),
                cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Аккаунт Todoist привязан TelegramUserId={TelegramUserId}",
            telegramUserId);

        return Result.Success();
    }

    private async Task ResetStateAsync(
        TodoistAuthorizationRequest pending,
        CancellationToken cancellationToken)
    {
        pending.User.State = DialogState.None;
        await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task NotifyAsync(
        TelegramUserId telegramUserId,
        string message,
        CancellationToken cancellationToken)
    {
        try
        {
            await _messageSender
                .SendTextAsync(telegramUserId, message, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Привязка уже сохранена; сбой уведомления не должен ломать страницу возврата.
            _logger.LogWarning(exception, "Не удалось отправить уведомление Todoist TelegramUserId={TelegramUserId}", telegramUserId);
        }
    }
}