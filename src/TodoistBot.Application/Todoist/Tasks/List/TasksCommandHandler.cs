namespace TodoistBot.Application.Todoist.Tasks.List;

using Microsoft.Extensions.Logging;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Срез /tasks: загрузка активных задач, фильтрация по эффективному проекту (фича 005),
/// сортировка/дерево, первая страница и снимок. Загрузка вынесена в <see cref="TaskListLoader"/>.
/// Выбор проекта фичи 004; без смены выбора.
/// </summary>
public sealed class TasksCommandHandler : ICommandHandler
{
    private readonly TodoistTaskAccess _access;
    private readonly TaskListLoader _loader;
    private readonly ITaskListViewStore _viewStore;
    private readonly TaskListRenderer _renderer;
    private readonly ITelegramMessageSender _messageSender;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TasksCommandHandler> _logger;

    public TasksCommandHandler(
        TodoistTaskAccess access,
        TaskListLoader loader,
        ITaskListViewStore viewStore,
        TaskListRenderer renderer,
        ITelegramMessageSender messageSender,
        TimeProvider timeProvider,
        ILogger<TasksCommandHandler> logger)
    {
        _access = access;
        _loader = loader;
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
        // per-user lock оборачивает обработчик (UpdateRouter); чтение выбора + формирование отфильтрованного списка
        // выполняются внутри одного _access.ExecuteAsync и согласованы для пользователя.
        var execution = await _access
            .ExecuteAsync(
                context.TelegramUserId,
                (access, token) => _loader.LoadAsync(context.TelegramUserId, access, token),
                cancellationToken)
            .ConfigureAwait(false);

        if (execution.IsFailure)
        {
            await _messageSender
                .SendTextAsync(context.TelegramUserId, TaskErrors.ToUserMessage(execution.Error), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Загрузка задач не удалась TelegramUserId={TelegramUserId} ErrorCode={ErrorCode}",
                context.TelegramUserId,
                execution.Error.Code);
            return Result.Success();
        }

        var snapshot = execution.Value.Value;
        if (snapshot.Items.Count == 0)
        {
            // Прежний открытый список инвалидируем: иначе /add (RefreshLatestAsync) обновил бы
            // старое сообщение другого проекта, оставив пустое сообщение висеть.
            var latest = await _viewStore
                .GetLatestAsync(context.TelegramUserId, cancellationToken)
                .ConfigureAwait(false);
            if (latest.IsSuccess)
            {
                await _viewStore
                    .RemoveAsync(context.TelegramUserId, latest.Value.MessageId, cancellationToken)
                    .ConfigureAwait(false);
            }

            // Фича 011: пустой список показывается с кнопками «➕ Добавить» и «🔄 Обновить».
            await _messageSender
                .SendTextWithCallbackButtonsAsync(
                    context.TelegramUserId,
                    TasksMessages.EmptyInProject(snapshot.ProjectName, snapshot.IsInbox),
                    [
                        new TelegramButton(TaskListRenderer.AddButtonLabel, TaskCallbackData.Add),
                        new TelegramButton(TaskListRenderer.RefreshButtonLabel, TaskCallbackData.Refresh),
                    ],
                    cancellationToken)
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
            snapshot.Items,
            snapshot.ProjectFilterId,
            snapshot.ProjectName,
            snapshot.IsInbox);
        var rendered = _renderer.Render(draftView);
        var sent = await _messageSender
            .SendRichMessageAsync(
                context.TelegramUserId,
                rendered.Message,
                rendered.Fallback,
                cancellationToken)
            .ConfigureAwait(false);

        var view = draftView with { MessageId = sent.MessageId };
        var saved = await _viewStore.SaveAsync(view, cancellationToken).ConfigureAwait(false);

        if (saved.IsFailure)
        {
            _logger.LogWarning(
                "Не удалось сохранить снимок списка TelegramUserId={TelegramUserId}",
                context.TelegramUserId);

            var noteText = rendered.Fallback.Text + "\n\n" + TasksMessages.ViewUnavailable;
            var noteMessage = new TelegramRichMessage(
                [.. rendered.Message.Paragraphs, new TelegramRichParagraph([new TelegramRichText(TasksMessages.ViewUnavailable)])],
                Array.Empty<TelegramRichButtonRow>());
            var noteFallback = new TelegramRichFallback(noteText, Array.Empty<IReadOnlyList<TelegramButton>>());

            await _messageSender
                .TryEditRichMessageAsync(
                    context.TelegramUserId,
                    sent.MessageId,
                    noteMessage,
                    noteFallback,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Список задач показан TelegramUserId={TelegramUserId} TaskCount={TaskCount} Page={Page}",
            context.TelegramUserId,
            snapshot.Items.Count,
            0);
        return Result.Success();
    }
}
