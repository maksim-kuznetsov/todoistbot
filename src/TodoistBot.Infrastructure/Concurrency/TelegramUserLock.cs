namespace TodoistBot.Infrastructure.Concurrency;

using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Сериализация обработки по пользователю: для каждого <see cref="TelegramUserId"/> —
/// отдельный <see cref="SemaphoreSlim"/>. Разные пользователи не блокируют друг друга.
/// Записи удаляются, когда исчезают активные держатели/ожидающие (защита от утечки словаря).
/// </summary>
public sealed class TelegramUserLock : ITelegramUserLock
{
    private readonly object _gate = new();
    private readonly Dictionary<long, LockEntry> _entries = new();

    public async Task<IAsyncDisposable> AcquireAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
    {
        LockEntry entry;
        lock (_gate)
        {
            if (!_entries.TryGetValue(telegramUserId.Value, out var existing))
            {
                existing = new LockEntry();
                _entries[telegramUserId.Value] = existing;
            }

            existing.RefCount++;
            entry = existing;
        }

        var acquired = false;
        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            acquired = true;
        }
        finally
        {
            if (!acquired)
            {
                Release(telegramUserId.Value, entry, releaseSemaphore: false);
            }
        }

        return new Releaser(this, telegramUserId.Value, entry);
    }

    private void Release(long key, LockEntry entry, bool releaseSemaphore)
    {
        if (releaseSemaphore)
        {
            entry.Semaphore.Release();
        }

        lock (_gate)
        {
            entry.RefCount--;
            if (entry.RefCount <= 0)
            {
                _entries.Remove(key);
                // RefCount == 0 под _gate гарантирует отсутствие держателей/ожидающих,
                // поэтому семафор можно безопасно освободить (иначе — утечка ресурсов).
                entry.Semaphore.Dispose();
            }
        }
    }

    private sealed class LockEntry
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int RefCount;
    }

    private sealed class Releaser : IAsyncDisposable
    {
        private readonly TelegramUserLock _owner;
        private readonly long _key;
        private readonly LockEntry _entry;
        private int _disposed;

        public Releaser(TelegramUserLock owner, long key, LockEntry entry)
        {
            _owner = owner;
            _key = key;
            _entry = entry;
        }

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _owner.Release(_key, _entry, releaseSemaphore: true);
            }

            return ValueTask.CompletedTask;
        }
    }
}
