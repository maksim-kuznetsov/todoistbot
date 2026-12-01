namespace TodoistBot.Infrastructure.Caching;

using System.Collections.Concurrent;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// In-process хранилище целевого сообщения списка для добавления задачи из списка.
/// Не переживает перезапуск (как и сам снимок); ключ — <c>TelegramUserId</c>.
/// </summary>
public sealed class MemoryTaskAddTargetStore : ITaskAddTargetStore
{
    private readonly ConcurrentDictionary<long, long> _targets = new();

    public Task SetAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
    {
        _targets[telegramUserId.Value] = messageId;
        return Task.CompletedTask;
    }

    public Task<long?> TakeAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        if (_targets.TryRemove(telegramUserId.Value, out var messageId))
        {
            return Task.FromResult<long?>(messageId);
        }

        return Task.FromResult<long?>(null);
    }

    public Task ClearAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        _targets.TryRemove(telegramUserId.Value, out _);
        return Task.CompletedTask;
    }
}
