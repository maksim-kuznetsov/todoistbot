namespace TodoistBot.Application.Todoist.Tasks.Common;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>Контекст доступа к Todoist конкретного пользователя.</summary>
public sealed record TodoistAccessContext(string AccessToken, string TodoistUserId)
{
    /// <summary>
    /// Маскирует access token: автогенерируемый <c>ToString()</c> у record печатал бы секрет,
    /// и токен мог бы утечь в лог или текст исключения.
    /// </summary>
    public override string ToString()
        => $"{nameof(TodoistAccessContext)} {{ {nameof(TodoistUserId)} = {TodoistUserId}, {nameof(AccessToken)} = *** }}";
}

/// <summary>Результат операции вместе с контекстом доступа (для привязки снимка к аккаунту).</summary>
public sealed record TodoistAccessResult<T>(T Value, TodoistAccessContext Context);

/// <summary>
/// Единая точка получения доступа к задачам: активная привязка, валидный токен,
/// однократный refresh при 401, инвалидация при повторном 401 и общий таймаут.
/// Вызывается под per-user lock из <c>UpdateRouter</c>.
/// </summary>
public sealed class TodoistTaskAccess
{
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly TodoistTokenManager _tokenManager;
    private readonly TaskManagementOptions _options;
    private readonly ILogger<TodoistTaskAccess> _logger;

    public TodoistTaskAccess(
        ITodoistBindingRepository bindingRepository,
        TodoistTokenManager tokenManager,
        IOptions<TaskManagementOptions> options,
        ILogger<TodoistTaskAccess> logger)
    {
        _bindingRepository = bindingRepository;
        _tokenManager = tokenManager;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Result<TodoistAccessContext>> GetContextAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            return Result.Failure<TodoistAccessContext>(TodoistErrors.NotLinked);
        }

        if (binding.Status == TodoistBindingStatus.Invalid)
        {
            return Result.Failure<TodoistAccessContext>(TodoistErrors.RelinkRequired);
        }

        var accessToken = await _tokenManager
            .GetValidAccessTokenAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (accessToken.IsFailure)
        {
            return Result.Failure<TodoistAccessContext>(accessToken.Error);
        }

        return Result.Success(new TodoistAccessContext(accessToken.Value, binding.TodoistUserId));
    }

    public async Task<Result<TodoistAccessResult<T>>> ExecuteAsync<T>(
        TelegramUserId telegramUserId,
        Func<TodoistAccessContext, CancellationToken, Task<Result<T>>> operation,
        CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding is null)
        {
            return Result.Failure<TodoistAccessResult<T>>(TodoistErrors.NotLinked);
        }

        if (binding.Status == TodoistBindingStatus.Invalid)
        {
            return Result.Failure<TodoistAccessResult<T>>(TodoistErrors.RelinkRequired);
        }

        var accessToken = await _tokenManager
            .GetValidAccessTokenAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (accessToken.IsFailure)
        {
            return Result.Failure<TodoistAccessResult<T>>(accessToken.Error);
        }

        var context = new TodoistAccessContext(accessToken.Value, binding.TodoistUserId);
        var result = await InvokeWithTimeoutAsync(operation, context, cancellationToken).ConfigureAwait(false);

        if (result.IsFailure && IsUnauthorized(result.Error))
        {
            var refreshed = await _tokenManager
                .ForceRefreshAsync(binding, cancellationToken)
                .ConfigureAwait(false);

            if (refreshed.IsFailure)
            {
                return Result.Failure<TodoistAccessResult<T>>(TaskErrors.FromRefresh(refreshed.Error));
            }

            context = context with { AccessToken = refreshed.Value };
            result = await InvokeWithTimeoutAsync(operation, context, cancellationToken).ConfigureAwait(false);

            if (result.IsFailure && IsUnauthorized(result.Error))
            {
                await _tokenManager
                    .InvalidateAsync(telegramUserId, cancellationToken)
                    .ConfigureAwait(false);
                return Result.Failure<TodoistAccessResult<T>>(TodoistErrors.RelinkRequired);
            }
        }

        if (result.IsSuccess)
        {
            return Result.Success(new TodoistAccessResult<T>(result.Value, context));
        }

        _logger.LogInformation(
            "Операция с задачами Todoist завершилась ошибкой TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
            telegramUserId,
            result.Error.Code);

        return Result.Failure<TodoistAccessResult<T>>(result.Error);
    }

    private async Task<Result<T>> InvokeWithTimeoutAsync<T>(
        Func<TodoistAccessContext, CancellationToken, Task<Result<T>>> operation,
        TodoistAccessContext context,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.OverallTimeoutSeconds));

        try
        {
            return await operation(context, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Result.Failure<T>(TaskErrors.OperationTimeout);
        }
    }

    private static bool IsUnauthorized(Error error)
        => string.Equals(error.Code, TodoistErrors.UnauthorizedCode, StringComparison.Ordinal);
}
