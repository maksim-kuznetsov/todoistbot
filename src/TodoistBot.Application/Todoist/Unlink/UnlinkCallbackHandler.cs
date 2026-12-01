namespace TodoistBot.Application.Todoist.Unlink;

using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;

/// <summary>Обработка inline-кнопок подтверждения отвязки.</summary>
public sealed class UnlinkCallbackHandler
{
    private const string Prefix = "td:unlink:";

    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly ITodoistOAuthClient _oAuthClient;
    private readonly ITodoistTokenProtector _tokenProtector;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UnlinkCallbackHandler> _logger;

    public UnlinkCallbackHandler(
        ITodoistBindingRepository bindingRepository,
        ITodoistOAuthClient oAuthClient,
        ITodoistTokenProtector tokenProtector,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        ILogger<UnlinkCallbackHandler> logger)
    {
        _bindingRepository = bindingRepository;
        _oAuthClient = oAuthClient;
        _tokenProtector = tokenProtector;
        _messageSender = messageSender;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public static bool CanHandle(string callbackData)
        => callbackData.StartsWith(Prefix, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(
        TelegramUserProfile profile,
        TelegramCallback callback,
        CancellationToken cancellationToken)
    {
        var parts = callback.Data.Split(':', 4);
        if (parts.Length != 4
            || (parts[2] != "ok" && parts[2] != "no")
            || string.IsNullOrWhiteSpace(parts[3]))
        {
            await AnswerAsync(callback, UnlinkMessages.StaleButton, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var isConfirm = parts[2] == "ok";
        var token = parts[3];
        var now = _timeProvider.GetUtcNow();

        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(profile.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null
            || binding.User.State != DialogState.AwaitingUnlinkConfirmation
            || binding.UnlinkRequestTokenHash is null
            || binding.UnlinkRequestExpiresAtUtc is null
            || binding.UnlinkRequestExpiresAtUtc <= now
            || !string.Equals(binding.UnlinkRequestTokenHash, SecureToken.Hash(token), StringComparison.Ordinal))
        {
            await AnswerAsync(callback, UnlinkMessages.StaleButton, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        binding.UnlinkRequestTokenHash = null;
        binding.UnlinkRequestExpiresAtUtc = null;
        binding.User.State = DialogState.None;
        binding.Version++;

        if (!isConfirm)
        {
            await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await AnswerAsync(callback, "Отвязка отменена.", cancellationToken).ConfigureAwait(false);
            await _messageSender
                .SendTextAsync(profile.TelegramUserId, UnlinkMessages.Cancelled, cancellationToken)
                .ConfigureAwait(false);
            return Result.Success();
        }

        // Гасим одноразовый токен до сетевого вызова, чтобы повторное нажатие не сработало.
        await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var revoked = await TryRevokeAsync(binding, cancellationToken).ConfigureAwait(false);

        // Фича 004: при успешной отвязке очищаем выбор проекта. research R9; FR-024 + V.
        binding.User.SelectedProjectId = null;
        _bindingRepository.Remove(binding);
        await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await AnswerAsync(callback, "Готово.", cancellationToken).ConfigureAwait(false);
        await _messageSender
            .SendTextAsync(
                profile.TelegramUserId,
                revoked ? UnlinkMessages.Success : TodoistErrors.RevokeFailed.Message,
                cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Аккаунт Todoist отвязан TelegramUserId={TelegramUserId} Revoked={Revoked}",
            profile.TelegramUserId,
            revoked);

        return Result.Success();
    }

    private async Task<bool> TryRevokeAsync(
        TodoistBinding binding,
        CancellationToken cancellationToken)
    {
        string? refreshToken = null;
        if (!string.IsNullOrWhiteSpace(binding.RefreshTokenProtected))
        {
            try
            {
                refreshToken = _tokenProtector.UnprotectRefresh(binding.RefreshTokenProtected);
            }
            catch (CryptographicException exception)
            {
                _logger.LogWarning(exception, "Не удалось расшифровать refresh token при отвязке");
            }
        }

        if (refreshToken is not null)
        {
            var result = await _oAuthClient
                .RevokeAsync(refreshToken, "refresh_token", cancellationToken)
                .ConfigureAwait(false);

            if (result.IsSuccess)
            {
                return true;
            }
        }

        try
        {
            var accessToken = _tokenProtector.UnprotectAccess(binding.AccessTokenProtected);
            var result = await _oAuthClient
                .RevokeAsync(accessToken, "access_token", cancellationToken)
                .ConfigureAwait(false);

            return result.IsSuccess;
        }
        catch (CryptographicException exception)
        {
            _logger.LogWarning(exception, "Не удалось расшифровать access token при отвязке");
            return false;
        }
    }

    private Task AnswerAsync(TelegramCallback callback, string text, CancellationToken cancellationToken)
        => _messageSender.AnswerCallbackAsync(callback.Id, text, cancellationToken);
}