namespace TodoistBot.UnitTests.Users;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Users;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;

public sealed class UserRegistrationServiceTests
{
    private readonly IUserRepository _repository = Substitute.For<IUserRepository>();
    private readonly FixedTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly UserRegistrationService _sut;

    public UserRegistrationServiceTests()
    {
        _sut = new UserRegistrationService(_repository, _timeProvider);
    }

    [Fact]
    public async Task GetOrCreateOrUpdateAsync_CreatesUser_WhenAbsent()
    {
        var profile = new TelegramUserProfile(TelegramUserId.From(100), "newbie", "Новичок");
        _repository.GetByTelegramUserIdAsync(profile.TelegramUserId, Arg.Any<CancellationToken>())
            .Returns((User?)null);

        var user = await _sut.GetOrCreateOrUpdateAsync(profile, CancellationToken.None);

        user.TelegramUserId.Should().Be(100);
        user.Username.Should().Be("newbie");
        user.FirstName.Should().Be("Новичок");
        user.CreatedAtUtc.Should().Be(_timeProvider.GetUtcNow());
        user.State.Should().Be(DialogState.None);

        _repository.Received(1).Add(Arg.Is<User>(u => u.TelegramUserId == 100));
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOrCreateOrUpdateAsync_UpdatesProfile_WhenNameChanged()
    {
        var existing = new User
        {
            Id = 5,
            TelegramUserId = 100,
            Username = "old",
            FirstName = "Старое",
            CreatedAtUtc = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
            State = DialogState.None,
        };
        _repository.GetByTelegramUserIdAsync(TelegramUserId.From(100), Arg.Any<CancellationToken>())
            .Returns(existing);

        var profile = new TelegramUserProfile(TelegramUserId.From(100), "new", "Новое");
        var user = await _sut.GetOrCreateOrUpdateAsync(profile, CancellationToken.None);

        user.Username.Should().Be("new");
        user.FirstName.Should().Be("Новое");
        user.CreatedAtUtc.Should().Be(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
        user.Id.Should().Be(5);

        _repository.DidNotReceive().Add(Arg.Any<User>());
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetOrCreateOrUpdateAsync_DoesNotPersist_WhenNothingChanged()
    {
        var existing = new User
        {
            Id = 5,
            TelegramUserId = 100,
            Username = "same",
            FirstName = "То же",
            CreatedAtUtc = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
        };
        _repository.GetByTelegramUserIdAsync(TelegramUserId.From(100), Arg.Any<CancellationToken>())
            .Returns(existing);

        var profile = new TelegramUserProfile(TelegramUserId.From(100), "same", "То же");
        var user = await _sut.GetOrCreateOrUpdateAsync(profile, CancellationToken.None);

        user.Should().BeSameAs(existing);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
