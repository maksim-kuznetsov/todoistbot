namespace TodoistBot.UnitTests.TestDoubles;

using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>Управляемое время для детерминированных тестов.</summary>
public sealed class TestTimeProvider : TimeProvider
{
    public TestTimeProvider(DateTimeOffset now)
    {
        UtcNow = now;
    }

    public DateTimeOffset UtcNow { get; set; }

    public override DateTimeOffset GetUtcNow() => UtcNow;

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}

/// <summary>Пустой асинхронный disposable для подмены блокировки.</summary>
public sealed class NoopAsyncDisposable : IAsyncDisposable
{
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Простое in-memory хранилище снимков списка для юнит-тестов.</summary>
public sealed class FakeTaskListViewStore : ITaskListViewStore
{
    private readonly Dictionary<(long UserId, long MessageId), TaskListView> _views = new();
    private readonly Dictionary<long, long> _latestByUser = new();

    public bool FailSave { get; set; }

    public Task<Result<TaskListView>> GetAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
    {
        var key = (telegramUserId.Value, messageId);
        if (!_views.TryGetValue(key, out var view))
        {
            return Task.FromResult(Result.Failure<TaskListView>(TaskErrors.ViewExpired));
        }

        return Task.FromResult(Result.Success(view));
    }

    public Task<Result<TaskListView>> GetLatestAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        if (!_latestByUser.TryGetValue(telegramUserId.Value, out var messageId))
        {
            return Task.FromResult(Result.Failure<TaskListView>(TaskErrors.ViewExpired));
        }

        return GetAsync(telegramUserId, messageId, cancellationToken);
    }

    public Task<Result> SaveAsync(TaskListView view, CancellationToken cancellationToken)
    {
        if (FailSave)
        {
            return Task.FromResult(Result.Failure(new Error("tasks.storage_failed", "Не удалось сохранить список.")));
        }

        _views[(view.OwnerTelegramUserId, view.MessageId)] = view;
        _latestByUser[view.OwnerTelegramUserId] = view.MessageId;
        return Task.FromResult(Result.Success());
    }

    public Task RemoveAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
    {
        _views.Remove((telegramUserId.Value, messageId));
        if (_latestByUser.TryGetValue(telegramUserId.Value, out var latest) && latest == messageId)
        {
            _latestByUser.Remove(telegramUserId.Value);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Простое in-memory хранилище целевого сообщения списка для юнит-тестов.</summary>
public sealed class FakeTaskAddTargetStore : ITaskAddTargetStore
{
    private readonly Dictionary<long, long> _targets = new();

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
        if (_targets.TryGetValue(telegramUserId.Value, out var messageId))
        {
            _targets.Remove(telegramUserId.Value);
            return Task.FromResult<long?>(messageId);
        }

        return Task.FromResult<long?>(null);
    }

    public Task ClearAsync(
        TelegramUserId telegramUserId,
        CancellationToken cancellationToken)
    {
        _targets.Remove(telegramUserId.Value);
        return Task.CompletedTask;
    }
}
