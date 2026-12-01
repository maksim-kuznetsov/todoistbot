namespace TodoistBot.UnitTests.Routing;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Help;
using TodoistBot.Application.Commands.Start;
using TodoistBot.Application.Commands.Unknown;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Application.Users;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

public sealed class UpdateRouterTests
{
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly IUserRepository _repository = Substitute.For<IUserRepository>();
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly ITodoistAuthorizationRequestRepository _requestRepository =
        Substitute.For<ITodoistAuthorizationRequestRepository>();
    private readonly ITodoistOAuthClient _oAuthClient = Substitute.For<ITodoistOAuthClient>();
    private readonly ITodoistTokenProtector _tokenProtector = Substitute.For<ITodoistTokenProtector>();
    private readonly ITelegramUserLock _userLock = CreateLock();
    private readonly UpdateRouter _sut;

    public UpdateRouterTests()
    {
        _repository.GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => new User
            {
                Id = 1,
                TelegramUserId = callInfo.Arg<TelegramUserId>().Value,
                FirstName = "Тест",
            });

        var registrationService = new UserRegistrationService(_repository, TimeProvider.System);

        var handlers = new ICommandHandler[]
        {
            new StartCommandHandler(
                _messageSender,
                _bindingRepository,
                NullLogger<StartCommandHandler>.Instance),
            new HelpCommandHandler(_messageSender, NullLogger<HelpCommandHandler>.Instance),
            new UnknownMessageHandler(_messageSender, NullLogger<UnknownMessageHandler>.Instance),
        };

        var commandDispatcher = new CommandDispatcher(handlers);
        var unlinkHandler = new UnlinkCallbackHandler(
            _bindingRepository,
            _oAuthClient,
            _tokenProtector,
            _messageSender,
            TimeProvider.System,
            NullLogger<UnlinkCallbackHandler>.Instance);
        var callbackDispatcher = new CallbackDispatcher(
            _messageSender,
            unlinkHandler,
            NullLogger<CallbackDispatcher>.Instance);
        var stateGuard = new DialogStateGuard(
            _requestRepository,
            _bindingRepository,
            _repository,
            _messageSender,
            NullLogger<DialogStateGuard>.Instance);

        _sut = new UpdateRouter(
            _userLock,
            registrationService,
            stateGuard,
            commandDispatcher,
            callbackDispatcher,
            NullLogger<UpdateRouter>.Instance);
    }

    [Fact]
    public async Task RouteMessageAsync_AcquiresLockForUser()
    {
        var profile = CreateProfile(55);

        await _sut.RouteMessageAsync(profile, "/start", CancellationToken.None);

        await _userLock.Received(1).AcquireAsync(TelegramUserId.From(55), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteMessageAsync_RegistersUser_BeforeDispatch()
    {
        var profile = CreateProfile(55);

        await _sut.RouteMessageAsync(profile, "/start", CancellationToken.None);

        await _repository.Received(1).GetByTelegramUserIdAsync(TelegramUserId.From(55), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteMessageAsync_ForwardsStartToSender()
    {
        await _sut.RouteMessageAsync(CreateProfile(55), "/start", CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(55),
            Arg.Is<string>(text => text.Contains("/help")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteMessageAsync_RoutesUnknownTextToFallback()
    {
        await _sut.RouteMessageAsync(CreateProfile(55), "неизвестный текст", CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(55),
            Arg.Is<string>(text => text.Contains(UnknownMessages.UnknownText)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteCallbackAsync_RepliesWithFallback()
    {
        var result = await _sut.RouteCallbackAsync(
            CreateProfile(55),
            new TelegramCallback("cb-1", "some:data", null),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(55),
            Arg.Is<string>(text => text.Contains("не поддерживается")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteMessageAsync_PropagatesCancellationToLock()
    {
        using var cts = new CancellationTokenSource();

        await _sut.RouteMessageAsync(CreateProfile(55), "/help", cts.Token);

        await _userLock.Received(1).AcquireAsync(TelegramUserId.From(55), cts.Token);
    }

    private static TelegramUserProfile CreateProfile(long id)
        => new(TelegramUserId.From(id), "tester", "Тест");

    private static ITelegramUserLock CreateLock()
    {
        var userLock = Substitute.For<ITelegramUserLock>();
        userLock
            .AcquireAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IAsyncDisposable>(new NoopDisposable()));
        return userLock;
    }

    private sealed class NoopDisposable : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}