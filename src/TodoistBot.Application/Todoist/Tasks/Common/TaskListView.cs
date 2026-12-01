namespace TodoistBot.Application.Todoist.Tasks.Common;

using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>Краткоживущий снимок списка задач, привязанный к сообщению Telegram.</summary>
public sealed record TaskListView(
    long OwnerTelegramUserId,
    string TodoistAccountId,
    long MessageId,
    int PageIndex,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<TaskListItem> Items,
    string? ProjectFilterId = null,
    string ProjectName = "Входящие",
    bool IsInbox = true);

/// <summary>Элемент снимка списка задач.</summary>
public sealed record TaskListItem(
    string TaskId,
    string Title,
    string DueText,
    DateTime? DueSortKey,
    bool IsBold,
    int PrioritySortKey,
    bool IsCompleted,
    int Depth = 0);

/// <summary>Порт краткоживущего хранилища снимков списка.</summary>
public interface ITaskListViewStore
{
    Task<Result<TaskListView>> GetAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken);

    Task<Result> SaveAsync(
        TaskListView view,
        CancellationToken cancellationToken);

    Task RemoveAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken);
}
