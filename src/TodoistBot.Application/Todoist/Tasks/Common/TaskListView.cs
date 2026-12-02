namespace TodoistBot.Application.Todoist.Tasks.Common;

using TodoistBot.Application.Todoist.Projects;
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
    string ProjectName = ProjectMessages.InboxName,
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

    /// <summary>
    /// Последний по времени снимок списка пользователя (для обновления/удаления открытого списка
    /// после <c>/add</c>). Возвращает только снимок владельца и только не истёкший; иначе — отказ.
    /// </summary>
    Task<Result<TaskListView>> GetLatestAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken);

    Task<Result> SaveAsync(
        TaskListView view,
        CancellationToken cancellationToken);

    Task RemoveAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken);
}
