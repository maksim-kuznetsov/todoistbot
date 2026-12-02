namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.Infrastructure.Caching;

public sealed class MemoryTaskAddTargetStoreTests
{
    private static MemoryTaskAddTargetStore CreateStore()
        => new(new MemoryCache(new MemoryCacheOptions()), Options.Create(new TaskManagementOptions()));

    [Fact]
    public async Task Take_WithoutSet_ReturnsNull()
    {
        var store = CreateStore();

        var target = await store.TakeAsync(TelegramUserId.From(1), CancellationToken.None);

        target.Should().BeNull();
    }

    [Fact]
    public async Task Set_Then_Take_ReturnsAndClears()
    {
        var store = CreateStore();
        await store.SetAsync(TelegramUserId.From(1), 777, CancellationToken.None);

        var first = await store.TakeAsync(TelegramUserId.From(1), CancellationToken.None);
        var second = await store.TakeAsync(TelegramUserId.From(1), CancellationToken.None);

        first.Should().Be(777);
        second.Should().BeNull();
    }

    [Fact]
    public async Task Clear_RemovesTarget()
    {
        var store = CreateStore();
        await store.SetAsync(TelegramUserId.From(1), 777, CancellationToken.None);

        await store.ClearAsync(TelegramUserId.From(1), CancellationToken.None);

        (await store.TakeAsync(TelegramUserId.From(1), CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Targets_AreIsolatedByUser()
    {
        var store = CreateStore();
        await store.SetAsync(TelegramUserId.From(1), 111, CancellationToken.None);
        await store.SetAsync(TelegramUserId.From(2), 222, CancellationToken.None);

        (await store.TakeAsync(TelegramUserId.From(1), CancellationToken.None)).Should().Be(111);
        (await store.TakeAsync(TelegramUserId.From(2), CancellationToken.None)).Should().Be(222);
    }
}
