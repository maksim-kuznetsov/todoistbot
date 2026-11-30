namespace TodoistBot.UnitTests.Concurrency;

using FluentAssertions;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.Infrastructure.Concurrency;

public sealed class TelegramUserLockTests
{
    private readonly TelegramUserLock _sut = new();

    [Fact]
    public async Task AcquireAsync_SerializesSameUser()
    {
        var userId = TelegramUserId.From(1);

        await using var first = await _sut.AcquireAsync(userId, CancellationToken.None);

        var secondAcquired = false;
        var secondTask = Task.Run(async () =>
        {
            await using var second = await _sut.AcquireAsync(userId, CancellationToken.None);
            secondAcquired = true;
        });

        await Task.Delay(75);
        secondAcquired.Should().BeFalse("обработка одного пользователя должна быть последовательной");

        await first.DisposeAsync();
        await secondTask.WaitAsync(TimeSpan.FromSeconds(5));
        secondAcquired.Should().BeTrue();
    }

    [Fact]
    public async Task AcquireAsync_DoesNotBlockDifferentUsers()
    {
        var firstUser = TelegramUserId.From(1);
        var secondUser = TelegramUserId.From(2);

        await using var first = await _sut.AcquireAsync(firstUser, CancellationToken.None);

        var secondAcquired = false;
        var secondTask = Task.Run(async () =>
        {
            await using var second = await _sut.AcquireAsync(secondUser, CancellationToken.None);
            secondAcquired = true;
        });

        await secondTask.WaitAsync(TimeSpan.FromSeconds(5));
        secondAcquired.Should().BeTrue("разные пользователи не должны блокировать друг друга");
    }

    [Fact]
    public async Task AcquireAsync_Throws_WhenCancelled()
    {
        var userId = TelegramUserId.From(1);
        await using var first = await _sut.AcquireAsync(userId, CancellationToken.None);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = async () => await _sut.AcquireAsync(userId, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task AcquireAsync_CanBeReacquired_AfterRelease()
    {
        var userId = TelegramUserId.From(1);

        await using (var handle = await _sut.AcquireAsync(userId, CancellationToken.None))
        {
            handle.Should().NotBeNull();
        }

        var act = async () =>
        {
            await using var again = await _sut.AcquireAsync(userId, CancellationToken.None);
        };

        await act.Should().NotThrowAsync();
    }
}
