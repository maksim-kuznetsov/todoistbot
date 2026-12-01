namespace TodoistBot.Application.Todoist.Tasks.Common;

using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Краткоживущее хранилище целевого сообщения списка для цикла добавления задачи из списка.
/// In-memory, per-user; не переживает перезапуск (как и снимок списка). Не содержит секретов.
/// См. data-model.md <c>ITaskAddTargetStore</c>.
/// </summary>
public interface ITaskAddTargetStore
{
    /// <summary>Запомнить сообщение списка, из которого начато добавление задачи.</summary>
    Task SetAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken);

    /// <summary>Вернуть и очистить целевое сообщение (при обработке текста задачи).</summary>
    Task<long?> TakeAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken);

    /// <summary>Очистить целевое сообщение (отмена/смена команды).</summary>
    Task ClearAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken);
}
