namespace TodoistBot.Application.Todoist.Authorization;

using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Управление сроком действия доступа Todoist: проактивное продление, ротация refresh token,
/// пометка привязки недействительной. Вызывается под per-user lock.
/// </summary>
public sealed class TodoistTokenManager
{
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly ITodoistOAuthClient _oAuthClient;
    private readonly ITodoistTokenProtector _tokenProtector;
    private readonly TodoistOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TodoistTokenManager> _logger;

    public TodoistTokenManager(
        ITodoistBindingRepository bindingRepository,
        ITodoistOAuthClient oAuthClient,
        ITodoistTokenProtector tokenProtector,
        IOptions<TodoistOptions> options,
        TimeProvider timeProvider,
        ILogger<TodoistTokenManager> logger)
    {
        _bindingRepository = bindingRepository;
        _oAuthClient = oAuthClient;
        _tokenProtector = tokenProtector;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result<string>> GetValidAccessTokenAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            return Result.Failure<string>(TodoistErrors.NotLinked);
        }

        if (binding.Status == TodoistBindingStatus.Invalid)
        {
            return Result.Failure<string>(TodoistErrors.RelinkRequired);
        }

        var now = _timeProvider.GetUtcNow();
        if (now < binding.AccessTokenExpiresAtUtc.AddSeconds(-_options.RefreshSkewSeconds))
        {
            try
            {
                return Result.Success(_tokenProtector.UnprotectAccess(binding.AccessTokenProtected));
            }
            catch (CryptographicException exception)
            {
                _logger.LogWarning(exception, "Не удалось расшифровать access token Todoist");
                await MarkInvalidAsync(binding, cancellationToken).ConfigureAwait(false);
                return Result.Failure<string>(TodoistErrors.RelinkRequired);
            }
        }

        return await ForceRefreshAsync(binding, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<string>> ForceRefreshAsync(
        TodoistBinding binding,
        CancellationToken cancellationToken)
    {
        if (binding.Status == TodoistBindingStatus.Invalid)
        {
            return Result.Failure<string>(TodoistErrors.RelinkRequired);
        }

        if (string.IsNullOrWhiteSpace(binding.RefreshTokenProtected))
        {
            // Legacy-приложение без refresh token: продлить доступ невозможно.
            await MarkInvalidAsync(binding, cancellationToken).ConfigureAwait(false);
            return Result.Failure<string>(TodoistErrors.RelinkRequired);
        }

        string refreshToken;
        try
        {
            refreshToken = _tokenProtector.UnprotectRefresh(binding.RefreshTokenProtected);
        }
        catch (CryptographicException exception)
        {
            _logger.LogWarning(exception, "Не удалось расшифровать refresh token Todoist");
            await MarkInvalidAsync(binding, cancellationToken).ConfigureAwait(false);
            return Result.Failure<string>(TodoistErrors.RelinkRequired);
        }

        var refreshed = await _oAuthClient
            .RefreshAsync(refreshToken, cancellationToken)
            .ConfigureAwait(false);

        if (refreshed.IsFailure)
        {
            if (refreshed.Error.Code == TodoistErrors.RelinkRequired.Code)
            {
                await MarkInvalidAsync(binding, cancellationToken).ConfigureAwait(false);
            }

            _logger.LogWarning(
                "Продление доступа Todoist не удалось ErrorCode={ErrorCode}",
                refreshed.Error.Code);
            return Result.Failure<string>(refreshed.Error);
        }

        binding.AccessTokenProtected = _tokenProtector.ProtectAccess(refreshed.Value.AccessToken);
        // RFC 6749 §6: refresh-ответ может не содержать новый refresh token. Обновляем его
        // только если он непустой, иначе затрём валидный токен зашифрованной пустой строкой.
        if (!string.IsNullOrWhiteSpace(refreshed.Value.RefreshToken))
        {
            binding.RefreshTokenProtected = _tokenProtector.ProtectRefresh(refreshed.Value.RefreshToken);
        }

        binding.AccessTokenExpiresAtUtc = refreshed.Value.ExpiresAtUtc;
        binding.GrantedScopes = refreshed.Value.Scope;
        binding.Status = TodoistBindingStatus.Active;
        binding.Version++;

        try
        {
            await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Не удалось сохранить продлённый доступ Todoist TelegramUserId={TelegramUserId}",
                binding.UserId);
            return Result.Failure<string>(TodoistErrors.Unavailable);
        }

        _logger.LogInformation("Доступ Todoist продлён TelegramUserId={TelegramUserId}", binding.UserId);
        return Result.Success(refreshed.Value.AccessToken);
    }

    public async Task InvalidateAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null || binding.Status == TodoistBindingStatus.Invalid)
        {
            return;
        }

        await MarkInvalidAsync(binding, cancellationToken).ConfigureAwait(false);
    }

    private async Task MarkInvalidAsync(TodoistBinding binding, CancellationToken cancellationToken)
    {
        binding.Status = TodoistBindingStatus.Invalid;
        binding.Version++;
        // Очистка состояния не должна отменяться токеном вызывающего запроса: иначе при отмене
        // инвалидация не сохранится, а исходная ошибка будет замаскирована.
        await _bindingRepository.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);

        _logger.LogWarning("Привязка Todoist помечена недействительной TelegramUserId={TelegramUserId}", binding.UserId);
    }
}