namespace TodoistBot.UnitTests.Todoist;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

public sealed class CompleteAuthorizationServiceTests
{
    private readonly ITodoistAuthorizationRequestRepository _requestRepository =
        Substitute.For<ITodoistAuthorizationRequestRepository>();
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly ITodoistOAuthClient _oAuthClient = Substitute.For<ITodoistOAuthClient>();
    private readonly ITodoistApiClient _apiClient = Substitute.For<ITodoistApiClient>();
    private readonly ITodoistTokenProtector _tokenProtector = Substitute.For<ITodoistTokenProtector>();
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly ITelegramUserLock _userLock = Substitute.For<ITelegramUserLock>();
    private readonly TestTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly CompleteAuthorizationService _service;

    public CompleteAuthorizationServiceTests()
    {
        _userLock
            .AcquireAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IAsyncDisposable>(new NoopAsyncDisposable()));

        _service = new CompleteAuthorizationService(
            _requestRepository,
            _bindingRepository,
            _userRepository,
            _oAuthClient,
            _apiClient,
            _tokenProtector,
            _messageSender,
            _userLock,
            _timeProvider,
            NullLogger<CompleteAuthorizationService>.Instance);
    }

    [Fact]
    public async Task Complete_ValidState_StoresActiveBindingAndResetsState()
    {
        var pending = CreatePending();
        _requestRepository
            .GetByStateHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(pending);
        _requestRepository
            .TryConsumeAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _oAuthClient
            .ExchangeCodeAsync("code", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistTokenSet(
                "access",
                "refresh",
                _timeProvider.UtcNow.AddHours(1),
                "data:read_write")));
        _apiClient
            .GetCurrentUserAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistAccount("todoist-1", "Аккаунт")));
        _bindingRepository
            .GetByUserIdAsync(pending.UserId, Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);
        _tokenProtector.ProtectAccess("access").Returns("protected-access");
        _tokenProtector.ProtectRefresh("refresh").Returns("protected-refresh");

        TodoistBinding? added = null;
        _bindingRepository
            .When(repository => repository.Add(Arg.Any<TodoistBinding>()))
            .Do(call => added = call.Arg<TodoistBinding>());

        var result = await _service.CompleteAsync("state", "code", null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        pending.User.State.Should().Be(DialogState.None);
        added.Should().NotBeNull();
        added!.Status.Should().Be(TodoistBindingStatus.Active);
        added.AccessTokenProtected.Should().Be("protected-access");
        added.RefreshTokenProtected.Should().Be("protected-refresh");
        added.DisplayName.Should().Be("Аккаунт");

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("привязан")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_AccessDenied_NotifiesAndResetsState()
    {
        var pending = CreatePending();
        _requestRepository
            .GetByStateHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(pending);
        _requestRepository
            .TryConsumeAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await _service.CompleteAsync("state", null, "access_denied", CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.AccessDenied.Code);
        pending.User.State.Should().Be(DialogState.None);
        await _oAuthClient.DidNotReceive().ExchangeCodeAsync(
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Доступ не предоставлен")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_UnknownState_ReturnsInvalidState()
    {
        _requestRepository
            .GetByStateHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((TodoistAuthorizationRequest?)null);

        var result = await _service.CompleteAsync("unknown", "code", null, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.StateInvalid.Code);
        await _messageSender.DidNotReceive().SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_ExchangeFailure_NotifiesAndResetsState()
    {
        var pending = CreatePending();
        _requestRepository
            .GetByStateHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(pending);
        _requestRepository
            .TryConsumeAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _oAuthClient
            .ExchangeCodeAsync("code", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTokenSet>(TodoistErrors.RateLimited));

        var result = await _service.CompleteAsync("state", "code", null, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.RateLimited.Code);
        pending.User.State.Should().Be(DialogState.None);
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Слишком много запросов")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_WithoutRefreshToken_StoresLegacyBindingWithoutProtectedRefresh()
    {
        var pending = CreatePending();
        _requestRepository
            .GetByStateHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(pending);
        _requestRepository
            .TryConsumeAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(true);
        _oAuthClient
            .ExchangeCodeAsync("code", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistTokenSet(
                "access",
                string.Empty,
                _timeProvider.UtcNow.AddYears(10),
                "data:read_write")));
        _apiClient
            .GetCurrentUserAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistAccount("todoist-1", "Аккаунт")));
        _bindingRepository
            .GetByUserIdAsync(pending.UserId, Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);
        _tokenProtector.ProtectAccess("access").Returns("protected-access");

        TodoistBinding? added = null;
        _bindingRepository
            .When(repository => repository.Add(Arg.Any<TodoistBinding>()))
            .Do(call => added = call.Arg<TodoistBinding>());

        var result = await _service.CompleteAsync("state", "code", null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        added.Should().NotBeNull();
        added!.RefreshTokenProtected.Should().BeEmpty();
        _tokenProtector.DidNotReceive().ProtectRefresh(Arg.Any<string>());
    }

    private TodoistAuthorizationRequest CreatePending()
        => new()
        {
            Id = 1,
            UserId = 1,
            StateHash = SecureToken.Hash("state"),
            CreatedAtUtc = _timeProvider.UtcNow.AddMinutes(-1),
            ExpiresAtUtc = _timeProvider.UtcNow.AddMinutes(10),
            User = new User
            {
                Id = 1,
                TelegramUserId = 42,
                FirstName = "Иван",
                State = DialogState.AwaitingTodoistAuthorization,
            },
        };
}