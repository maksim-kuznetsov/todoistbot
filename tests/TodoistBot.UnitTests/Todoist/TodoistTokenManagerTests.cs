namespace TodoistBot.UnitTests.Todoist;

using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

public sealed class TodoistTokenManagerTests
{
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly ITodoistOAuthClient _oAuthClient = Substitute.For<ITodoistOAuthClient>();
    private readonly ITodoistTokenProtector _tokenProtector = Substitute.For<ITodoistTokenProtector>();
    private readonly TestTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly TodoistTokenManager _manager;

    public TodoistTokenManagerTests()
    {
        _manager = new TodoistTokenManager(
            _bindingRepository,
            _oAuthClient,
            _tokenProtector,
            Options.Create(new TodoistOptions
            {
                ClientId = "id",
                ClientSecret = "secret",
                RedirectUri = "http://localhost/callback",
                RefreshSkewSeconds = 300,
            }),
            _timeProvider,
            NullLogger<TodoistTokenManager>.Instance);
    }

    [Fact]
    public async Task GetValidToken_WhenNotExpired_ReturnsUnprotectedAccess()
    {
        var binding = CreateBinding(expiresAt: _timeProvider.UtcNow.AddHours(1));
        _bindingRepository
            .GetByTelegramUserIdAsync(TelegramUserId.From(42), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector.UnprotectAccess("protected-access").Returns("access");

        var result = await _manager.GetValidAccessTokenAsync(TelegramUserId.From(42), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("access");
        await _oAuthClient.DidNotReceive().RefreshAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetValidToken_WhenExpired_RefreshesAndRotatesRefresh()
    {
        var binding = CreateBinding(expiresAt: _timeProvider.UtcNow.AddMinutes(-1));
        _bindingRepository
            .GetByTelegramUserIdAsync(TelegramUserId.From(42), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector.UnprotectRefresh("protected-refresh").Returns("old-refresh");
        _oAuthClient
            .RefreshAsync("old-refresh", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistTokenSet(
                "new-access",
                "new-refresh",
                _timeProvider.UtcNow.AddHours(1),
                "data:read_write")));
        _tokenProtector.ProtectAccess("new-access").Returns("new-protected-access");
        _tokenProtector.ProtectRefresh("new-refresh").Returns("new-protected-refresh");

        var result = await _manager.GetValidAccessTokenAsync(TelegramUserId.From(42), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("new-access");
        binding.AccessTokenProtected.Should().Be("new-protected-access");
        binding.RefreshTokenProtected.Should().Be("new-protected-refresh");
        binding.Status.Should().Be(TodoistBindingStatus.Active);
        await _bindingRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetValidToken_InvalidGrant_MarksBindingInvalid()
    {
        var binding = CreateBinding(expiresAt: _timeProvider.UtcNow.AddMinutes(-1));
        _bindingRepository
            .GetByTelegramUserIdAsync(TelegramUserId.From(42), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector.UnprotectRefresh("protected-refresh").Returns("refresh");
        _oAuthClient
            .RefreshAsync("refresh", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTokenSet>(TodoistErrors.RelinkRequired));

        var result = await _manager.GetValidAccessTokenAsync(TelegramUserId.From(42), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        binding.Status.Should().Be(TodoistBindingStatus.Invalid);
        await _bindingRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetValidToken_RateLimited_DoesNotInvalidateBinding()
    {
        var binding = CreateBinding(expiresAt: _timeProvider.UtcNow.AddMinutes(-1));
        _bindingRepository
            .GetByTelegramUserIdAsync(TelegramUserId.From(42), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector.UnprotectRefresh("protected-refresh").Returns("refresh");
        _oAuthClient
            .RefreshAsync("refresh", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTokenSet>(TodoistErrors.RateLimited));

        var result = await _manager.GetValidAccessTokenAsync(TelegramUserId.From(42), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        binding.Status.Should().Be(TodoistBindingStatus.Active);
    }

    [Fact]
    public async Task GetValidToken_CorruptedCiphertext_MarksBindingInvalid()
    {
        var binding = CreateBinding(expiresAt: _timeProvider.UtcNow.AddHours(1));
        _bindingRepository
            .GetByTelegramUserIdAsync(TelegramUserId.From(42), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector
            .UnprotectAccess("protected-access")
            .Throws(new CryptographicException("bad payload"));

        var result = await _manager.GetValidAccessTokenAsync(TelegramUserId.From(42), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        binding.Status.Should().Be(TodoistBindingStatus.Invalid);
    }

    [Fact]
    public async Task GetValidToken_LegacyBindingWithoutRefresh_MarksInvalidWhenExpired()
    {
        var binding = CreateBinding(expiresAt: _timeProvider.UtcNow.AddMinutes(-1));
        binding.RefreshTokenProtected = string.Empty;
        _bindingRepository
            .GetByTelegramUserIdAsync(TelegramUserId.From(42), Arg.Any<CancellationToken>())
            .Returns(binding);

        var result = await _manager.GetValidAccessTokenAsync(TelegramUserId.From(42), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        binding.Status.Should().Be(TodoistBindingStatus.Invalid);
        await _oAuthClient.DidNotReceive().RefreshAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static TodoistBinding CreateBinding(DateTimeOffset expiresAt)
        => new()
        {
            Id = 1,
            UserId = 1,
            TodoistUserId = "todoist-1",
            DisplayName = "Аккаунт",
            AccessTokenProtected = "protected-access",
            RefreshTokenProtected = "protected-refresh",
            AccessTokenExpiresAtUtc = expiresAt,
            GrantedScopes = "data:read_write",
            LinkedAtUtc = DateTimeOffset.UtcNow,
            LastValidatedAtUtc = DateTimeOffset.UtcNow,
            Status = TodoistBindingStatus.Active,
            Version = 1,
        };
}