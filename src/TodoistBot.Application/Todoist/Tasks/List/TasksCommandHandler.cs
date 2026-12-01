namespace TodoistBot.Application.Todoist.Tasks.List;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;

/// <summary>Срез /tasks: загрузка активных задач, сортировка, первая страница и снимок.</summary>
public sealed class TasksCommandHandler : ICommandHandler
{
    private readonly TodoistTaskAccess _access;
    private readonly ITodoistApiClient _apiClient;
    private readonly ITaskListViewStore _viewStore;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TasksCommandHandler> _logger;

    public TasksCommandHandler(
        TodoistTaskAccess access,
        ITodoistApiClient apiClient,
        ITaskListViewStore viewStore,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        ILogger<TasksCommandHandler> logger)
    {
        _access = access;
        _apiClient = apiClient;
        _viewStore = viewStore;
        _renderer = renderer;
        _messageSender = messageSender;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public bool CanHandle(CommandContext context)
        => string.Equals(context.Command, BotCommands.Tasks, StringComparison.Ordinal);

    public async Task<Result> HandleAsync(CommandContext context, CancellationToken cancellationToken)
    {
        var execution = await _access
            .ExecuteAsync(
                context.TelegramUserId,
                LoadTasksAsync,
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, MapError(execution.Error), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Загрузка задач не удалась TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                execution.Error.Code);
            return Result.Success();
        }

        var items = execution.Value.Value.Items;
        if (items.Count == 0)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, TasksMessages.Empty, cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Список задач пуст TelegramUserId={TelegramUserId}",
                context.TelegramUserId);
            return Result.Success();
        }

        var now = _timeProvider.GetUtcNow();
        var draftView = new TaskListView(
            context.TelegramUserId.Value,
            execution.Value.Context.TodoistUserId,
            0,
            0,
            now,
            items);
        var rendered = _renderer.Render(draftView);
        var sent = await _messageSender
            .SendTextWithKeyboardAsync(
                context.TelegramUserId,
                rendered.Text,
                rendered.ButtonRows,
                cancellationToken)
            .ConfigureAwait(false);

        var view = draftView with { MessageId = sent.MessageId };
        var saved = await _viewStore.SaveAsync(view, cancellationToken).ConfigureAwait(false);

        if (saved.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось сохранить снимок списка TelegramUserId={TelegramUserId}",
                context.TelegramUserId);
            await _messageSender
                .TryEditTextWithKeyboardAsync(
                    context.TelegramUserId,
                    sent.MessageId,
                    rendered.Text + "\n\n" + TasksMessages.ViewUnavailable,
                    Array.Empty<IReadOnlyList<TelegramButton>>(),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Список задач показан TelegramUserId={TelegramUserId} TaskCount={TaskCount} Page={Page}",
            context.TelegramUserId,
            items.Count,
            0);
        return Result.Success();
    }

    private async Task<Result<TaskListData>> LoadTasksAsync(
        TodoistAccessContext access,
        CancellationToken cancellationToken)
    {
        var tasksTask = _apiClient.GetActiveTasksAsync(access.AccessToken, cancellationToken);
        var projectsTask = _apiClient.GetProjectsAsync(access.AccessToken, cancellationToken);
        await Task.WhenAll(tasksTask, projectsTask).ConfigureAwait(false);

        var tasks = await tasksTask.ConfigureAwait(false);
        if (tasks.IsFailure)
        {
            return Result.Failure<TaskListData>(tasks.Error);
        }

        var projects = await projectsTask.ConfigureAwait(false);
        if (projects.IsFailure)
        {
            return Result.Failure<TaskListData>(projects.Error);
        }

        var projectNames = projects.Value
            .GroupBy(project => project.Id, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.First().IsInbox ? "Входящие" : group.First().Name,
                StringComparer.Ordinal);

        return Result.Success(new TaskListData(
            _renderer.MapAndSort(tasks.Value, projectNames)));
    }

    private static string MapError(Error error)
    {
        if (error.Code == TodoistErrors.NotLinked.Code)
        {
            return TodoistErrors.NotLinked.Message;
        }

        if (error.Code == TodoistErrors.UnauthorizedCode
            || error.Code == TodoistErrors.RelinkRequired.Code)
        {
            return TodoistErrors.RelinkRequired.Message;
        }

        if (error.Code == TaskErrors.InsufficientScope.Code)
        {
            return TaskErrors.InsufficientScope.Message;
        }

        if (error.Code == TodoistErrors.RateLimited.Code)
        {
            return TodoistErrors.RateLimited.Message;
        }

        if (error.Code == TaskErrors.ListUnavailable.Code
            || error.Code == TaskErrors.OperationTimeoutCode)
        {
            return TaskErrors.ListUnavailable.Message;
        }

        return error.Message;
    }

    private sealed record TaskListData(IReadOnlyList<TaskListItem> Items);
}
