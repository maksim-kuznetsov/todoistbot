namespace TodoistBot.Infrastructure.Todoist;

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Results;

/// <summary>
/// OAuth2-клиент Todoist: обмен кода, продление и отзыв токенов.
/// Токен-эндпоинты не ретраятся: код одноразовый, refresh token ротируется.
/// </summary>
public sealed class TodoistOAuthClient : ITodoistOAuthClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly TodoistOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TodoistOAuthClient> _logger;

    public TodoistOAuthClient(
        HttpClient httpClient,
        IOptions<TodoistOptions> options,
        TimeProvider timeProvider,
        ILogger<TodoistOAuthClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public Task<Result<TodoistTokenSet>> ExchangeCodeAsync(string code, CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = _options.ClientId,
            ["client_secret"] = _options.ClientSecret,
            ["code"] = code,
            ["redirect_uri"] = _options.RedirectUri,
        };

        return RequestTokenAsync(fields, isRefresh: false, cancellationToken);
    }

    public Task<Result<TodoistTokenSet>> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["client_id"] = _options.ClientId,
            ["client_secret"] = _options.ClientSecret,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        };

        return RequestTokenAsync(fields, isRefresh: true, cancellationToken);
    }

    public async Task<Result> RevokeAsync(string token, string tokenTypeHint, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.RevokeUrl);
            var basic = Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"{_options.ClientId}:{_options.ClientSecret}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["token"] = token,
                ["token_type_hint"] = tokenTypeHint,
            });

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return Result.Success();
            }

            _logger.LogWarning(
                "Не удалось отозвать токен Todoist: HTTP {StatusCode}",
                (int)response.StatusCode);
            return Result.Failure(TodoistErrors.RevokeFailed);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Истёк таймаут отзыва токена Todoist");
            return Result.Failure(TodoistErrors.RevokeFailed);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Сетевая ошибка при отзыве токена Todoist");
            return Result.Failure(TodoistErrors.RevokeFailed);
        }
    }

    private async Task<Result<TodoistTokenSet>> RequestTokenAsync(
        Dictionary<string, string> fields,
        bool isRefresh,
        CancellationToken cancellationToken)
    {
        try
        {
            using var content = new FormUrlEncodedContent(fields);
            using var response = await _httpClient
                .PostAsync(_options.TokenUrl, content, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "OAuth-запрос Todoist завершился с HTTP {StatusCode} (refresh={IsRefresh})",
                    (int)response.StatusCode,
                    isRefresh);
                return Result.Failure<TodoistTokenSet>(MapFailure((int)response.StatusCode, isRefresh));
            }

            await using var stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            var payload = await JsonSerializer
                .DeserializeAsync<TokenResponse>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);

            _logger.LogInformation(
                "OAuth-ответ Todoist: access={HasAccess} refresh={HasRefresh} expires_in={HasExpiresIn} "
                + "scope={HasScope} content_type={ContentType} content_length={ContentLength}",
                !string.IsNullOrWhiteSpace(payload?.AccessToken),
                !string.IsNullOrWhiteSpace(payload?.RefreshToken),
                payload?.ExpiresIn is not null,
                !string.IsNullOrWhiteSpace(payload?.Scope),
                response.Content.Headers.ContentType?.MediaType,
                response.Content.Headers.ContentLength);

            if (payload is null
                || string.IsNullOrWhiteSpace(payload.AccessToken)
                || payload.ExpiresIn is null
                || payload.ExpiresIn <= 0)
            {
                _logger.LogWarning("OAuth-ответ Todoist не содержит обязательных полей");
                return Result.Failure<TodoistTokenSet>(
                    isRefresh ? TodoistErrors.RelinkRequired : TodoistErrors.ExchangeFailed);
            }

            // Legacy-приложения Todoist могут не выдавать refresh token.
            // Тогда привязка работает до истечения access token, без автопродления.
            var expiresAt = _timeProvider.GetUtcNow().AddSeconds(payload.ExpiresIn.Value);
            return Result.Success(new TodoistTokenSet(
                payload.AccessToken,
                payload.RefreshToken ?? string.Empty,
                expiresAt,
                payload.Scope ?? _options.Scopes));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Истёк таймаут OAuth-запроса Todoist (refresh={IsRefresh})", isRefresh);
            // Таймаут — временная ошибка: привязку не инвалидируем, иначе разовый сетевой
            // сбой потребовал бы повторного /link.
            return Result.Failure<TodoistTokenSet>(TodoistErrors.Unavailable);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Сетевая ошибка OAuth-запроса Todoist");
            return Result.Failure<TodoistTokenSet>(TodoistErrors.Unavailable);
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "Невалидный JSON в OAuth-ответе Todoist (refresh={IsRefresh})", isRefresh);
            return Result.Failure<TodoistTokenSet>(
                isRefresh ? TodoistErrors.RelinkRequired : TodoistErrors.ExchangeFailed);
        }
    }

    private static Error MapFailure(int statusCode, bool isRefresh)
    {
        if (statusCode == 429)
        {
            return TodoistErrors.RateLimited;
        }

        if (statusCode >= 500)
        {
            // Временная недоступность Todoist: привязка остаётся валидной.
            return TodoistErrors.Unavailable;
        }

        // Терминальный отказ (400/401/403 и т.п.): при refresh refresh token больше не принимается.
        return isRefresh ? TodoistErrors.RelinkRequired : TodoistErrors.ExchangeFailed;
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("token_type")] string? TokenType,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("scope")] string? Scope);
}