namespace TodoistBot.Application.Todoist.Status;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;

/// <summary>Срез команды <c>/status</c>: состояние привязки и проверка актуальности доступа.</summary>
public sealed class StatusCommandHandler : ICommandHandler
{
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly TodoistTokenManager _tokenManager;
    private readonly ITodoistApiClient _apiClient;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StatusCommandHandler> _logger;

    public StatusCommandHandler(
        ITodoistBindingRepository bindingRepository,
        TodoistTokenManager tokenManager,
        ITodoistApiClient apiClient,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        ILogger<StatusCommandHandler> logger)
    {
        _bindingRepository = bindingRepository;
        _tokenManager = tokenManager;
        _apiClient = apiClient;
        _messageSender = messageSender;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Status, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            await SendAsync(context, StatusMessages.NotLinked, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        if (binding.Status == TodoistBindingStatus.Invalid)
        {
            await SendAsync(context, StatusMessages.Invalid, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var accessToken = await _tokenManager
            .GetValidAccessTokenAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (accessToken.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось получить доступ Todoist для /status TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                accessToken.Error.Code);

            var message = accessToken.Error.Code == TodoistErrors.RelinkRequired.Code
                ? StatusMessages.Invalid
                : accessToken.Error.Message;

            await SendAsync(context, message, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        var account = await _apiClient
            .GetCurrentUserAsync(accessToken.Value, cancellationToken)
            .ConfigureAwait(false);

        if (account.IsFailure && account.Error.Code == TodoistErrors.UnauthorizedCode)
        {
            var refreshed = await _tokenManager
                .ForceRefreshAsync(binding, cancellationToken)
                .ConfigureAwait(false);

            if (refreshed.IsFailure)
            {
                _logger.LogWarning(
                    "Не удалось продлить доступ для /status TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                    context.TelegramUserId,
                    refreshed.Error.Code);

                if (refreshed.Error.Code == TodoistErrors.RelinkRequired.Code)
                {
                    await SendAsync(context, StatusMessages.Invalid, cancellationToken).ConfigureAwait(false);
                    return Result.Success();
                }

                // Временный сбой (недоступность/лимит): показываем последнее известное состояние,
                // без подталкивания к повторной привязке (spec сценарий 4 / SC-005).
                var message = refreshed.Error.Code == TodoistErrors.StatusUnavailable.Code
                    || refreshed.Error.Code == TodoistErrors.RateLimited.Code
                        ? StatusMessages.BuildUnavailable(binding)
                        : refreshed.Error.Message;

                await SendAsync(context, message, cancellationToken).ConfigureAwait(false);
                return Result.Success();
            }

            account = await _apiClient
                .GetCurrentUserAsync(refreshed.Value, cancellationToken)
                .ConfigureAwait(false);
        }

        // Даже свежевыданный токен не принят — доступ продлить нельзя, привязка недействительна.
        if (account.IsFailure && account.Error.Code == TodoistErrors.UnauthorizedCode)
        {
            await _tokenManager.InvalidateAsync(context.TelegramUserId, cancellationToken).ConfigureAwait(false);
            _logger.LogWarning(
                "Повторный 401 после refresh: привязка инвалидирована TelegramUserId={TelegramUserId}",
                context.TelegramUserId);
            await SendAsync(context, StatusMessages.Invalid, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        if (account.IsFailure)
        {
            _logger.LogWarning(
                "Проверка профиля Todoist для /status не удалась TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                account.Error.Code);

            if (account.Error.Code == TodoistErrors.StatusUnavailable.Code
                || account.Error.Code == TodoistErrors.RateLimited.Code)
            {
                await SendAsync(
                        context,
                        StatusMessages.BuildUnavailable(binding),
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await SendAsync(context, account.Error.Message, cancellationToken).ConfigureAwait(false);
            }

            return Result.Success();
        }

        if (!string.Equals(binding.DisplayName, account.Value.DisplayName, StringComparison.Ordinal))
        {
            binding.DisplayName = account.Value.DisplayName;
        }

        binding.LastValidatedAtUtc = _timeProvider.GetUtcNow();
        binding.Version++;
        await _bindingRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await SendAsync(context, StatusMessages.BuildActive(binding), cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Выполнена команда /status TelegramUserId={TelegramUserId} Status=Active",
            context.TelegramUserId);
        return Result.Success();
    }

    private Task SendAsync(CommandContext context, string text, CancellationToken cancellationToken)
        => _messageSender.SendTextAsync(context.TelegramUserId, text, cancellationToken);
}