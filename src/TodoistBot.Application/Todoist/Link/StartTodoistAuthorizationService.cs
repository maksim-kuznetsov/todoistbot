namespace TodoistBot.Application.Todoist.Link;

using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;

/// <summary>Начало OAuth2-привязки: одноразовая ссылка на страницу Todoist.</summary>
public sealed class StartTodoistAuthorizationService
{
    private readonly ITodoistBindingRepository _bindingRepository;
    private readonly ITodoistAuthorizationRequestRepository _requestRepository;
    private readonly IUserRepository _userRepository;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TodoistOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StartTodoistAuthorizationService> _logger;

    public StartTodoistAuthorizationService(
        ITodoistBindingRepository bindingRepository,
        ITodoistAuthorizationRequestRepository requestRepository,
        IUserRepository userRepository,
        ITelegramMessageSender messageSender,
        IOptions<TodoistOptions> options,
        TimeProvider timeProvider,
        ILogger<StartTodoistAuthorizationService> logger)
    {
        _bindingRepository = bindingRepository;
        _requestRepository = requestRepository;
        _userRepository = userRepository;
        _messageSender = messageSender;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<Result> StartAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var binding = await _bindingRepository
            .GetByTelegramUserIdAsync(context.TelegramUserId, cancellationToken)
            .ConfigureAwait(false);

        if (binding?.Status == TodoistBindingStatus.Active)
        {
            await _messageSender
                .SendTextAsync(
                    context.TelegramUserId,
                    LinkMessages.BuildAlreadyLinked(binding.DisplayName),
                    cancellationToken)
                .ConfigureAwait(false);

            return Result.Success();
        }

        var now = _timeProvider.GetUtcNow();
        await _requestRepository.DeleteExpiredAsync(now, cancellationToken).ConfigureAwait(false);

        var state = SecureToken.CreateState();
        var stateHash = SecureToken.Hash(state);
        var expiresAt = now.AddMinutes(_options.PendingLinkLifetimeMinutes);

        await _requestRepository
            .ReplaceForUserAsync(context.User.Id, stateHash, now, expiresAt, cancellationToken)
            .ConfigureAwait(false);

        context.User.State = DialogState.AwaitingTodoistAuthorization;
        await _userRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var authorizationUrl = BuildAuthorizationUrl(state);
        try
        {
            await _messageSender
                .SendTextWithUrlButtonAsync(
                    context.TelegramUserId,
                    LinkMessages.BuildPrompt(_options.PendingLinkLifetimeMinutes),
                    LinkMessages.ButtonText,
                    authorizationUrl,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // Ссылка не дошла: откатываем ожидание и удаляем одноразовый запрос, иначе пользователь
            // «застрянет» в AwaitingTodoistAuthorization без возможности завершить привязку.
            _logger.LogWarning(
                exception,
                "Не удалось отправить ссылку привязки Todoist TelegramUserId={TelegramUserId}",
                context.TelegramUserId);

            context.User.State = DialogState.None;
            await _userRepository.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
            await _requestRepository
                .DeleteForUserAsync(context.User.Id, CancellationToken.None)
                .ConfigureAwait(false);

            return Result.Failure(TodoistErrors.StartFailed);
        }

        _logger.LogInformation(
            "Начата привязка Todoist TelegramUserId={TelegramUserId} ExpiresAtUtc={ExpiresAtUtc}",
            context.TelegramUserId,
            expiresAt);

        return Result.Success();
    }

    private string BuildAuthorizationUrl(string state)
    {
        var query = new StringBuilder();
        Append(query, "client_id", _options.ClientId);
        Append(query, "scope", _options.Scopes);
        Append(query, "state", state);
        Append(query, "response_type", "code");
        Append(query, "redirect_uri", _options.RedirectUri);

        // Отбрасываем фрагмент: параметры после '#' ушли бы в браузер как якорь и не доехали
        // до Todoist. Учитываем также URL, уже заканчивающийся на '?' (иначе получился бы '?&').
        var baseUrl = _options.AuthorizationUrl;
        var hashIndex = baseUrl.IndexOf('#', StringComparison.Ordinal);
        if (hashIndex >= 0)
        {
            baseUrl = baseUrl[..hashIndex];
        }

        var separator = baseUrl.Length == 0 || baseUrl.EndsWith("?", StringComparison.Ordinal)
            ? string.Empty
            : baseUrl.Contains('?', StringComparison.Ordinal) ? "&" : "?";

        return $"{baseUrl}{separator}{query}";
    }

    private static void Append(StringBuilder query, string name, string value)
    {
        if (query.Length > 0)
        {
            query.Append('&');
        }

        query.Append(name).Append('=').Append(Uri.EscapeDataString(value));
    }
}