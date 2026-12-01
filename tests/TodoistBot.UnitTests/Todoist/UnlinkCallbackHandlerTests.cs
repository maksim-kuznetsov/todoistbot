namespace TodoistBot.UnitTests.Todoist;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

public sealed class UnlinkCallbackHandlerTests
{
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly ITodoistOAuthClient _oAuthClient = Substitute.For<ITodoistOAuthClient>();
    private readonly ITodoistTokenProtector _tokenProtector = Substitute.For<ITodoistTokenProtector>();
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly TestTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly UnlinkCallbackHandler _handler;

    public UnlinkCallbackHandlerTests()
    {
        _handler = new UnlinkCallbackHandler(
            _bindingRepository,
            _oAuthClient,
            _tokenProtector,
            _messageSender,
            _timeProvider,
            NullLogger<UnlinkCallbackHandler>.Instance);

        _tokenProtector.UnprotectRefresh("protected-refresh").Returns("refresh");
        _tokenProtector.UnprotectAccess("protected-access").Returns("access");
    }

    [Fact]
    public async Task Confirm_RevokesAccessAndDeletesBinding()
    {
        var token = SecureToken.CreateConfirmationToken();
        var binding = CreateBinding(token);
        _oAuthClient
            .RevokeAsync("refresh", "refresh_token", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        var result = await _handler.HandleAsync(
            CreateProfile(),
            new TelegramCallback("cb", $"td:unlink:ok:{token}", null),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _bindingRepository.Received(1).Remove(binding);
        binding.User.State.Should().Be(DialogState.None);
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("отвязан")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancel_ClearsConfirmationWithoutRevoke()
    {
        var token = SecureToken.CreateConfirmationToken();
        var binding = CreateBinding(token);

        var result = await _handler.HandleAsync(
            CreateProfile(),
            new TelegramCallback("cb", $"td:unlink:no:{token}", null),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        binding.UnlinkRequestTokenHash.Should().BeNull();
        binding.UnlinkRequestExpiresAtUtc.Should().BeNull();
        binding.User.State.Should().Be(DialogState.None);
        _bindingRepository.DidNotReceive().Remove(Arg.Any<TodoistBinding>());
        await _oAuthClient.DidNotReceive().RevokeAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StaleToken_AnswersCallbackWithoutChanges()
    {
        CreateBinding("valid-token");

        var result = await _handler.HandleAsync(
            CreateProfile(),
            new TelegramCallback("cb", "td:unlink:ok:wrong-token", null),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _messageSender.Received(1).AnswerCallbackAsync(
            "cb",
            Arg.Is<string>(text => text.Contains("устарела")),
            Arg.Any<CancellationToken>());
        _bindingRepository.DidNotReceive().Remove(Arg.Any<TodoistBinding>());
    }

    [Fact]
    public async Task RevokeFailure_StillDeletesBindingAndSuggestsManualRevoke()
    {
        var token = SecureToken.CreateConfirmationToken();
        var binding = CreateBinding(token);
        _oAuthClient
            .RevokeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure(TodoistErrors.RevokeFailed));

        var result = await _handler.HandleAsync(
            CreateProfile(),
            new TelegramCallback("cb", $"td:unlink:ok:{token}", null),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _bindingRepository.Received(1).Remove(binding);
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("вручную")),
            Arg.Any<CancellationToken>());
    }

    private TodoistBinding CreateBinding(string token)
    {
        var binding = new TodoistBinding
        {
            Id = 1,
            UserId = 1,
            TodoistUserId = "todoist-1",
            DisplayName = "Аккаунт",
            AccessTokenProtected = "protected-access",
            RefreshTokenProtected = "protected-refresh",
            AccessTokenExpiresAtUtc = _timeProvider.UtcNow.AddHours(1),
            GrantedScopes = "data:read_write",
            LinkedAtUtc = _timeProvider.UtcNow,
            LastValidatedAtUtc = _timeProvider.UtcNow,
            Status = TodoistBindingStatus.Active,
            UnlinkRequestTokenHash = SecureToken.Hash(token),
            UnlinkRequestExpiresAtUtc = _timeProvider.UtcNow.AddMinutes(10),
            Version = 1,
            User = new User
            {
                Id = 1,
                TelegramUserId = 42,
                FirstName = "Иван",
                State = DialogState.AwaitingUnlinkConfirmation,
            },
        };

        _bindingRepository
            .GetByTelegramUserIdAsync(TelegramUserId.From(42), Arg.Any<CancellationToken>())
            .Returns(binding);

        return binding;
    }

    private static TelegramUserProfile CreateProfile()
        => new(TelegramUserId.From(42), "tester", "Иван");
}