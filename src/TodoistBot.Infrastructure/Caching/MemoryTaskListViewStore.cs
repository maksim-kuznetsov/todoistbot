namespace TodoistBot.Infrastructure.Caching;

using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// In-process снимок списка задач. Не является источником истины, не переживает перезапуск
/// и не содержит токенов. Ключ всегда включает TelegramUserId и MessageId.
/// </summary>
public sealed class MemoryTaskListViewStore : ITaskListViewStore
{
    private readonly IMemoryCache _cache;
    private readonly TaskManagementOptions _options;
    private readonly TimeProvider _timeProvider;

    // Индекс «последнее сообщение списка пользователя» для обновления открытого списка после /add.
    // Не переживает перезапуск (как и сам снимок); ключ — TelegramUserId.
    private readonly ConcurrentDictionary<long, long> _latestMessageByUser = new();

    public MemoryTaskListViewStore(
        IMemoryCache cache,
        IOptions<TaskManagementOptions> options,
        TimeProvider timeProvider)
    {
        _cache = cache;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public Task<Result<TaskListView>> GetAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
    {
        var key = BuildKey(telegramUserId, messageId);
        if (!_cache.TryGetValue(key, out TaskListView? view) || view is null)
        {
            // Запись могла быть вытеснена из кэша по памяти — чистим «мёртвый» индекс
            // последнего сообщения, иначе он навсегда указывает на несуществующий снимок.
            _latestMessageByUser.TryRemove(new KeyValuePair<long, long>(telegramUserId.Value, messageId));
            return Task.FromResult(Result.Failure<TaskListView>(TaskErrors.ViewExpired));
        }

        var isExpired = view.CreatedAtUtc.AddMinutes(_options.ViewLifetimeMinutes) <= _timeProvider.GetUtcNow();
        if (isExpired || view.OwnerTelegramUserId != telegramUserId.Value)
        {
            _cache.Remove(key);
            // Если это был последний открытый список пользователя — убрать и его индекс.
            _latestMessageByUser.TryRemove(new KeyValuePair<long, long>(telegramUserId.Value, messageId));
            return Task.FromResult(Result.Failure<TaskListView>(TaskErrors.ViewExpired));
        }

        return Task.FromResult(Result.Success(view));
    }

    public Task<Result<TaskListView>> GetLatestAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        if (!_latestMessageByUser.TryGetValue(telegramUserId.Value, out var messageId))
        {
            return Task.FromResult(Result.Failure<TaskListView>(TaskErrors.ViewExpired));
        }

        return GetAsync(telegramUserId, messageId, cancellationToken);
    }

    public Task<Result> SaveAsync(TaskListView view, CancellationToken cancellationToken)
    {
        var key = BuildKey(view.OwnerTelegramUserId, view.MessageId);
        _cache.Set(
            key,
            view,
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(_options.ViewLifetimeMinutes),
            });

        // Индекс обновляем после записи в кэш: иначе параллельный GetLatestAsync мог бы увидеть
        // новый MessageId, которого ещё нет в кэше, и вернуть ViewExpired при валидном списке.
        _latestMessageByUser[view.OwnerTelegramUserId] = view.MessageId;

        return Task.FromResult(Result.Success());
    }

    public Task RemoveAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
    {
        _cache.Remove(BuildKey(telegramUserId, messageId));
        _latestMessageByUser.TryRemove(new KeyValuePair<long, long>(telegramUserId.Value, messageId));
        return Task.CompletedTask;
    }

    private static string BuildKey(TelegramUserId telegramUserId, long messageId)
        => BuildKey(telegramUserId.Value, messageId);

    private static string BuildKey(long telegramUserId, long messageId)
        => $"tasks:view:{telegramUserId}:{messageId}";
}
