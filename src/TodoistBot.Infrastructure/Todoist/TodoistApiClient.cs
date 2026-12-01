namespace TodoistBot.Infrastructure.Todoist;

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Results;

/// <summary>Клиент Todoist API v1 (профиль аккаунта).</summary>
public sealed class TodoistApiClient : ITodoistApiClient
{
    private readonly HttpClient _httpClient;
    private readonly TodoistOptions _options;
    private readonly ILogger<TodoistApiClient> _logger;

    public TodoistApiClient(
        HttpClient httpClient,
        IOptions<TodoistOptions> options,
        ILogger<TodoistApiClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<Result<TodoistAccount>> GetCurrentUserAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                $"{_options.ApiBaseUrl.TrimEnd('/')}/api/v1/user");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return Result.Failure<TodoistAccount>(TodoistErrors.Unauthorized);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return Result.Failure<TodoistAccount>(TodoistErrors.RelinkRequired);
            }

            if ((int)response.StatusCode == 429)
            {
                return Result.Failure<TodoistAccount>(TodoistErrors.RateLimited);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Запрос профиля Todoist завершился с HTTP {StatusCode}",
                    (int)response.StatusCode);
                return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
            }

            await using var stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            using var document = await JsonDocument
                .ParseAsync(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            var root = document.RootElement;
            var id = root.TryGetProperty("id", out var idElement)
                ? idElement.ToString()
                : string.Empty;

            string? displayName = null;
            if (root.TryGetProperty("full_name", out var fullName) && !string.IsNullOrWhiteSpace(fullName.GetString()))
            {
                displayName = fullName.GetString();
            }
            else if (root.TryGetProperty("name", out var name) && !string.IsNullOrWhiteSpace(name.GetString()))
            {
                displayName = name.GetString();
            }

            if (string.IsNullOrWhiteSpace(id))
            {
                _logger.LogWarning("Ответ Todoist user не содержит идентификатор аккаунта");
                return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
            }

            return Result.Success(new TodoistAccount(
                id,
                displayName ?? "Аккаунт Todoist"));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Истёк таймаут запроса профиля Todoist");
            return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(exception, "Сетевая ошибка запроса профиля Todoist");
            return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "Некорректный JSON в ответе Todoist user");
            return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
        }
    }
}