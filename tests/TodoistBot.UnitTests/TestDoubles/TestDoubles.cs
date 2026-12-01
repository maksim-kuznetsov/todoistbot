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

    public Task<Result> SaveAsync(TaskListView view, CancellationToken cancellationToken)
    {
        if (FailSave)
        {
            return Task.FromResult(Result.Failure(new Error("tasks.storage_failed", "Не удалось сохранить список.")));
        }

        _views[(view.OwnerTelegramUserId, view.MessageId)] = view;
        return Task.FromResult(Result.Success());
    }

    public Task RemoveAsync(
        TelegramUserId telegramUserId,
        long messageId,
        CancellationToken cancellationToken)
    {
        _views.Remove((telegramUserId.Value, messageId));
        return Task.CompletedTask;
    }
}
