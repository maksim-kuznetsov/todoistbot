namespace TodoistBot.Infrastructure.Todoist;

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly.Timeout;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>Клиент Todoist API v1: профиль, активные задачи, проекты, создание и закрытие задач.</summary>
public sealed class TodoistApiClient : ITodoistApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>Верхняя граница числа страниц пагинации (защита от бесконечного курсора).</summary>
    private const int MaxPages = 1000;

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
            if (root.ValueKind != JsonValueKind.Object)
            {
                _logger.LogWarning("Ответ Todoist user имеет неожиданный формат (корень не объект)");
                return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
            }

            var id = root.TryGetProperty("id", out var idElement)
                ? idElement.ToString()
                : string.Empty;

            string? displayName = null;
            if (root.TryGetProperty("full_name", out var fullName)
                && fullName.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(fullName.GetString()))
            {
                displayName = fullName.GetString();
            }
            else if (root.TryGetProperty("name", out var name)
                && name.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(name.GetString()))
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
        catch (TimeoutRejectedException)
        {
            _logger.LogWarning("Истёк таймаут запроса профиля Todoist");
            return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Сетевая ошибка запроса профиля Todoist: {ExceptionType}", exception.GetType().Name);
            return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
        }
        catch (JsonException)
        {
            _logger.LogWarning("Некорректный JSON в ответе Todoist user");
            return Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable);
        }
    }

    public async Task<Result<IReadOnlyList<TodoistTask>>> GetActiveTasksAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        var pages = await GetPaginatedAsync<TaskDto>(
                accessToken,
                "/api/v1/tasks",
                TaskErrors.ListUnavailable,
                cancellationToken)
            .ConfigureAwait(false);

        if (pages.IsFailure)
        {
            return Result.Failure<IReadOnlyList<TodoistTask>>(pages.Error);
        }

        var tasks = new List<TodoistTask>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var dto in pages.Value)
        {
            var task = MapTask(dto);
            if (task is not null && ids.Add(task.Id))
            {
                tasks.Add(task);
            }
        }

        return Result.Success<IReadOnlyList<TodoistTask>>(tasks);
    }

    public async Task<Result<IReadOnlyList<TodoistProject>>> GetProjectsAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        var pages = await GetPaginatedAsync<ProjectDto>(
                accessToken,
                "/api/v1/projects",
                ProjectErrors.ProjectListUnavailable,
                cancellationToken)
            .ConfigureAwait(false);

        if (pages.IsFailure)
        {
            return Result.Failure<IReadOnlyList<TodoistProject>>(pages.Error);
        }

        var projects = new List<TodoistProject>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var dto in pages.Value)
        {
            if (string.IsNullOrWhiteSpace(dto.Id) || string.IsNullOrWhiteSpace(dto.Name) || !ids.Add(dto.Id))
            {
                continue;
            }

            projects.Add(new TodoistProject(dto.Id, dto.Name, dto.InboxProject));
        }

        return Result.Success<IReadOnlyList<TodoistProject>>(projects);
    }

    public async Task<Result<TodoistTask>> CreateTaskAsync(
        string accessToken,
        string content,
        string? projectId,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_options.ApiBaseUrl.TrimEnd('/')}/api/v1/tasks");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var payload = new CreateTaskRequest
            {
                Content = content,
                ProjectId = string.IsNullOrWhiteSpace(projectId) ? null : projectId,
            };
            request.Content = new StringContent(
                JsonSerializer.Serialize(payload, JsonOptions),
                Encoding.UTF8,
                "application/json");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return Result.Failure<TodoistTask>(TodoistErrors.Unauthorized);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return Result.Failure<TodoistTask>(TaskErrors.InsufficientScope);
            }

            if ((int)response.StatusCode == 429)
            {
                return Result.Failure<TodoistTask>(TodoistErrors.RateLimited);
            }

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                return Result.Failure<TodoistTask>(
                    string.IsNullOrWhiteSpace(projectId) ? TaskErrors.CreationRejected : ProjectErrors.ProjectUnavailable);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Result.Failure<TodoistTask>(ProjectErrors.ProjectUnavailable);
            }

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Создание задачи Todoist завершилось с HTTP {StatusCode}",
                    (int)response.StatusCode);
                return Result.Failure<TodoistTask>(TaskErrors.CreationUncertain);
            }

            await using var stream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            var dto = await JsonSerializer
                .DeserializeAsync<TaskDto>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            var task = dto is null ? null : MapTask(dto);

            if (task is null)
            {
                _logger.LogWarning("Ответ создания задачи Todoist не содержит идентификатор");
                return Result.Failure<TodoistTask>(TaskErrors.CreationUncertain);
            }

            return Result.Success(task);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Истёк таймаут создания задачи Todoist");
            return Result.Failure<TodoistTask>(TaskErrors.CreationUncertain);
        }
        catch (TimeoutRejectedException)
        {
            _logger.LogWarning("Истёк таймаут создания задачи Todoist");
            return Result.Failure<TodoistTask>(TaskErrors.CreationUncertain);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Сетевая ошибка создания задачи Todoist: {ExceptionType}", exception.GetType().Name);
            return Result.Failure<TodoistTask>(TaskErrors.CreationUncertain);
        }
        catch (JsonException)
        {
            _logger.LogWarning("Некорректный JSON в ответе создания задачи Todoist");
            return Result.Failure<TodoistTask>(TaskErrors.CreationUncertain);
        }
    }

    public Task<Result> CloseTaskAsync(
        string accessToken,
        string taskId,
        CancellationToken cancellationToken)
        => ChangeTaskStateAsync(
            accessToken,
            taskId,
            action: "close",
            badRequestError: TaskErrors.CompletionFailed,
            uncertainError: TaskErrors.CompletionUncertain,
            logAction: "закрытия",
            cancellationToken);

    public Task<Result> ReopenTaskAsync(
        string accessToken,
        string taskId,
        CancellationToken cancellationToken)
        => ChangeTaskStateAsync(
            accessToken,
            taskId,
            action: "reopen",
            badRequestError: TaskErrors.ReopenFailed,
            uncertainError: TaskErrors.ReopenUncertain,
            logAction: "возврата",
            cancellationToken);

    private async Task<Result> ChangeTaskStateAsync(
        string accessToken,
        string taskId,
        string action,
        Error badRequestError,
        Error uncertainError,
        string logAction,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_options.ApiBaseUrl.TrimEnd('/')}/api/v1/tasks/{Uri.EscapeDataString(taskId)}/{action}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NoContent || response.IsSuccessStatusCode)
            {
                return Result.Success();
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return Result.Failure(TodoistErrors.Unauthorized);
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return Result.Failure(TaskErrors.InsufficientScope);
            }

            if ((int)response.StatusCode == 429)
            {
                return Result.Failure(TodoistErrors.RateLimited);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Result.Failure(TaskErrors.TaskNotFound);
            }

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                return Result.Failure(badRequestError);
            }

            _logger.LogWarning(
                "Изменение состояния задачи Todoist завершилось с HTTP {StatusCode}",
                (int)response.StatusCode);
            return Result.Failure(uncertainError);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Истёк таймаут {LogAction} задачи Todoist", logAction);
            return Result.Failure(uncertainError);
        }
        catch (TimeoutRejectedException)
        {
            _logger.LogWarning("Истёк таймаут {LogAction} задачи Todoist", logAction);
            return Result.Failure(uncertainError);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(
                "Сетевая ошибка {LogAction} задачи Todoist: {ExceptionType}",
                logAction,
                exception.GetType().Name);
            return Result.Failure(uncertainError);
        }
    }

    private async Task<Result<IReadOnlyList<TDto>>> GetPaginatedAsync<TDto>(
        string accessToken,
        string path,
        Error unavailableError,
        CancellationToken cancellationToken)
    {
        try
        {
            var items = new List<TDto>();
            string? cursor = null;
            var seenCursors = new HashSet<string>(StringComparer.Ordinal);
            var pagesRead = 0;

            while (true)
            {
                // Верхняя граница: сервер/прокси с «новым» курсором на каждой странице не должен
                // крутить цикл бесконечно, накапливая items в памяти.
                if (++pagesRead > MaxPages)
                {
                    _logger.LogWarning("Превышено допустимое число страниц пагинации Todoist ({MaxPages})", MaxPages);
                    return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
                }

                var query = cursor is null
                    ? "?limit=200"
                    : $"?limit=200&cursor={Uri.EscapeDataString(cursor)}";
                using var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"{_options.ApiBaseUrl.TrimEnd('/')}{path}{query}");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                using var response = await _httpClient
                    .SendAsync(request, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "Чтение данных Todoist завершилось с HTTP {StatusCode}",
                        (int)response.StatusCode);
                    return Result.Failure<IReadOnlyList<TDto>>(MapReadError(response.StatusCode, unavailableError));
                }

                await using var stream = await response.Content
                    .ReadAsStreamAsync(cancellationToken)
                    .ConfigureAwait(false);
                var page = await JsonSerializer
                    .DeserializeAsync<PaginatedDto<TDto>>(stream, JsonOptions, cancellationToken)
                    .ConfigureAwait(false);

                if (page?.Results is null)
                {
                    _logger.LogWarning("Ответ Todoist не содержит список результатов");
                    return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
                }

                items.AddRange(page.Results);

                if (string.IsNullOrWhiteSpace(page.NextCursor))
                {
                    break;
                }

                if (!seenCursors.Add(page.NextCursor))
                {
                    _logger.LogWarning("Todoist вернул повторяющийся курсор пагинации");
                    return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
                }

                cursor = page.NextCursor;
            }

            return Result.Success<IReadOnlyList<TDto>>(items);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Истёк таймаут чтения данных Todoist");
            return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
        }
        catch (TimeoutRejectedException)
        {
            _logger.LogWarning("Истёк таймаут чтения данных Todoist");
            return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning("Сетевая ошибка чтения данных Todoist: {ExceptionType}", exception.GetType().Name);
            return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
        }
        catch (JsonException)
        {
            _logger.LogWarning("Некорректный JSON в ответе Todoist");
            return Result.Failure<IReadOnlyList<TDto>>(unavailableError);
        }
    }

    private static Error MapReadError(HttpStatusCode statusCode, Error unavailableError)
        => statusCode switch
        {
            HttpStatusCode.Unauthorized => TodoistErrors.Unauthorized,
            HttpStatusCode.Forbidden => TaskErrors.InsufficientScope,
            _ when (int)statusCode == 429 => TodoistErrors.RateLimited,
            _ => unavailableError,
        };

    private static TodoistTask? MapTask(TaskDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Id))
        {
            return null;
        }

        TodoistDue? due = null;
        if (dto.Due is { } dueDto && !string.IsNullOrWhiteSpace(dueDto.Date))
        {
            due = new TodoistDue(dueDto.Date, dueDto.Timezone, dueDto.IsRecurring);
        }

        return new TodoistTask(
            dto.Id,
            dto.Content ?? string.Empty,
            string.IsNullOrWhiteSpace(dto.ProjectId) ? null : dto.ProjectId,
            Math.Clamp(dto.Priority ?? 1, 1, 4),
            due,
            dto.Checked,
            dto.IsDeleted,
            dto.AddedAt,
            string.IsNullOrWhiteSpace(dto.ParentId) ? null : dto.ParentId);
    }

    private sealed class PaginatedDto<T>
    {
        public PaginatedDto()
        {
        }

        [JsonPropertyName("results")]
        public List<T>? Results { get; init; }

        [JsonPropertyName("next_cursor")]
        public string? NextCursor { get; init; }
    }

    private sealed class TaskDto
    {
        public TaskDto()
        {
        }

        [JsonPropertyName("id")]
        public string? Id { get; init; }

        [JsonPropertyName("content")]
        public string? Content { get; init; }

        [JsonPropertyName("project_id")]
        public string? ProjectId { get; init; }

        [JsonPropertyName("priority")]
        public int? Priority { get; init; }

        [JsonPropertyName("checked")]
        public bool Checked { get; init; }

        [JsonPropertyName("is_deleted")]
        public bool IsDeleted { get; init; }

        [JsonPropertyName("added_at")]
        public DateTimeOffset? AddedAt { get; init; }

        [JsonPropertyName("parent_id")]
        public string? ParentId { get; init; }

        [JsonPropertyName("due")]
        public DueDto? Due { get; init; }
    }

    private sealed class DueDto
    {
        public DueDto()
        {
        }

        [JsonPropertyName("date")]
        public string? Date { get; init; }

        [JsonPropertyName("timezone")]
        public string? Timezone { get; init; }

        [JsonPropertyName("is_recurring")]
        public bool IsRecurring { get; init; }
    }

    private sealed class ProjectDto
    {
        public ProjectDto()
        {
        }

        [JsonPropertyName("id")]
        public string? Id { get; init; }

        [JsonPropertyName("name")]
        public string? Name { get; init; }

        [JsonPropertyName("inbox_project")]
        public bool InboxProject { get; init; }
    }

    private sealed class CreateTaskRequest
    {
        [JsonPropertyName("content")]
        public string Content { get; init; } = string.Empty;

        // null => не отправлять project_id; задача создаётся во «Входящих».
        [JsonPropertyName("project_id")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ProjectId { get; init; }
    }
}
