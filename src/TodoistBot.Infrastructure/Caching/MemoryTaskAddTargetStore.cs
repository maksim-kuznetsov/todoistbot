namespace TodoistBot.Infrastructure.Caching;

using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// In-process хранилище целевого сообщения списка для добавления задачи из списка.
/// Не переживает перезапуск (как и сам снимок); ключ — <c>TelegramUserId</c>.
/// Записи имеют TTL (<see cref="TaskManagementOptions.ViewLifetimeMinutes"/>), как и снимок списка,
/// чтобы «брошенный» режим добавления не жил до перезапуска процесса.
/// </summary>
public sealed class MemoryTaskAddTargetStore : ITaskAddTargetStore
{
    private const string KeyPrefix = "tasks:addtarget:";

    private readonly IMemoryCache _cache;
    private readonly TaskManagementOptions _options;

    public MemoryTaskAddTargetStore(IMemoryCache cache, IOptions<TaskManagementOptions> options)
    {
        _cache = cache;
        _options = options.Value;
    }

    public Task SetAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
    {
        _cache.Set(
            BuildKey(telegramUserId),
            messageId,
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(_options.ViewLifetimeMinutes),
            });

        return Task.CompletedTask;
    }

    public Task<long?> TakeAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        var key = BuildKey(telegramUserId);
        if (_cache.TryGetValue(key, out long messageId))
        {
            _cache.Remove(key);
            return Task.FromResult<long?>(messageId);
        }

        return Task.FromResult<long?>(null);
    }

    public Task ClearAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        _cache.Remove(BuildKey(telegramUserId));
        return Task.CompletedTask;
    }

    private static string BuildKey(TelegramUserId telegramUserId)
        => $"{KeyPrefix}{telegramUserId.Value}";
}
