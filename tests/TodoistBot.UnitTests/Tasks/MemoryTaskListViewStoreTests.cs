namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.Infrastructure.Caching;
using TodoistBot.UnitTests.TestDoubles;

public sealed class MemoryTaskListViewStoreTests
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly TestTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryTaskListViewStore _store;

    public MemoryTaskListViewStoreTests()
    {
        _store = new MemoryTaskListViewStore(
            _cache,
            Options.Create(new TaskManagementOptions()),
            _timeProvider);
    }

    [Fact]
    public async Task SaveAndGet_ReturnViewForOwnerAndMessage()
    {
        var view = CreateView();

        (await _store.SaveAsync(view, CancellationToken.None)).IsSuccess.Should().BeTrue();
        var loaded = await _store.GetAsync(TelegramUserId.From(TaskTestContext.TelegramUserIdValue), TaskTestContext.MessageId, CancellationToken.None);

        loaded.IsSuccess.Should().BeTrue();
        loaded.Value.Should().BeEquivalentTo(view);
    }

    [Fact]
    public async Task Get_WithDifferentMessageOrUser_ReturnsExpired()
    {
        await _store.SaveAsync(CreateView(), CancellationToken.None);

        (await _store.GetAsync(TelegramUserId.From(TaskTestContext.TelegramUserIdValue), 888, CancellationToken.None))
            .IsFailure.Should().BeTrue();
        (await _store.GetAsync(TelegramUserId.From(99), TaskTestContext.MessageId, CancellationToken.None))
            .IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Get_AfterLifetime_ReturnsExpired()
    {
        await _store.SaveAsync(CreateView(), CancellationToken.None);
        _timeProvider.Advance(TimeSpan.FromMinutes(16));

        var loaded = await _store.GetAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);

        loaded.IsFailure.Should().BeTrue();
        loaded.Error.Code.Should().Be(TaskErrors.ViewExpired.Code);
    }

    [Fact]
    public async Task Remove_DeletesView()
    {
        await _store.SaveAsync(CreateView(), CancellationToken.None);
        await _store.RemoveAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);

        (await _store.GetAsync(
                TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
                TaskTestContext.MessageId,
                CancellationToken.None))
            .IsFailure.Should().BeTrue();
    }

    // ===== Фича 010: последний открытый список =====

    [Fact]
    public async Task GetLatest_WithoutView_ReturnsExpired()
    {
        var loaded = await _store.GetLatestAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            CancellationToken.None);

        loaded.IsFailure.Should().BeTrue();
        loaded.Error.Code.Should().Be(TaskErrors.ViewExpired.Code);
    }

    [Fact]
    public async Task GetLatest_AfterSave_ReturnsLastSavedMessage()
    {
        await _store.SaveAsync(CreateView(111), CancellationToken.None);
        await _store.SaveAsync(CreateView(222), CancellationToken.None);

        var loaded = await _store.GetLatestAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            CancellationToken.None);

        loaded.IsSuccess.Should().BeTrue();
        loaded.Value.MessageId.Should().Be(222);
    }

    [Fact]
    public async Task GetLatest_AfterLifetime_ReturnsExpiredAndClearsIndex()
    {
        await _store.SaveAsync(CreateView(), CancellationToken.None);
        _timeProvider.Advance(TimeSpan.FromMinutes(16));

        var loaded = await _store.GetLatestAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            CancellationToken.None);

        loaded.IsFailure.Should().BeTrue();
        loaded.Error.Code.Should().Be(TaskErrors.ViewExpired.Code);
    }

    [Fact]
    public async Task GetLatest_AfterRemove_ReturnsExpired()
    {
        await _store.SaveAsync(CreateView(), CancellationToken.None);
        await _store.RemoveAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            TaskTestContext.MessageId,
            CancellationToken.None);

        (await _store.GetLatestAsync(
                TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
                CancellationToken.None))
            .IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task GetLatest_ForOtherUser_ReturnsExpired()
    {
        await _store.SaveAsync(CreateView(), CancellationToken.None);

        (await _store.GetLatestAsync(TelegramUserId.From(99), CancellationToken.None))
            .IsFailure.Should().BeTrue();
    }

    private TaskListView CreateView()
        => CreateView(TaskTestContext.MessageId);

    private TaskListView CreateView(long messageId)
        => new(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            messageId,
            0,
            _timeProvider.GetUtcNow(),
            [TaskTestContext.Item("task-1")]);
}
