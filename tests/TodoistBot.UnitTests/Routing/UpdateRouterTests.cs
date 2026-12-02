namespace TodoistBot.UnitTests.Routing;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Help;
using TodoistBot.Application.Commands.Start;
using TodoistBot.Application.Commands.Unknown;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.Complete;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Application.Users;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

public sealed class UpdateRouterTests
{
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly IUserRepository _repository = Substitute.For<IUserRepository>();
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly ITodoistAuthorizationRequestRepository _requestRepository =
        Substitute.For<ITodoistAuthorizationRequestRepository>();
    private readonly ITodoistOAuthClient _oAuthClient = Substitute.For<ITodoistOAuthClient>();
    private readonly ITodoistTokenProtector _tokenProtector = Substitute.For<ITodoistTokenProtector>();
    private readonly ITodoistApiClient _apiClient = Substitute.For<ITodoistApiClient>();
    private readonly ITaskListViewStore _viewStore = Substitute.For<ITaskListViewStore>();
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
        var taskOptions = Options.Create(new TaskManagementOptions());
        var tokenManager = new TodoistTokenManager(
            _bindingRepository,
            _oAuthClient,
            _tokenProtector,
            Options.Create(new TodoistOptions()),
            TimeProvider.System,
            NullLogger<TodoistTokenManager>.Instance);
        var taskAccess = new TodoistTaskAccess(
            _bindingRepository,
            tokenManager,
            taskOptions,
            NullLogger<TodoistTaskAccess>.Instance);
        var renderer = new TaskListRenderer(taskOptions);
        var projectSelectionService = new ProjectSelectionService(
            taskAccess,
            _apiClient,
            _repository,
            NullLogger<ProjectSelectionService>.Instance);
        var taskListLoader = new TaskListLoader(
            _apiClient,
            renderer,
            projectSelectionService,
            NullLogger<TaskListLoader>.Instance);
        var taskListRefresher = new TaskListRefresher(
            _viewStore,
            taskAccess,
            taskListLoader,
            renderer,
            _messageSender,
            TimeProvider.System,
            taskOptions,
            NullLogger<TaskListRefresher>.Instance);
        var tasksPageHandler = new TasksPageCallbackHandler(
            _viewStore,
            taskAccess,
            renderer,
            taskListRefresher,
            _messageSender,
            taskOptions,
            NullLogger<TasksPageCallbackHandler>.Instance);
        var tasksRefreshHandler = new TasksRefreshCallbackHandler(
            _viewStore,
            taskListRefresher,
            _messageSender,
            NullLogger<TasksRefreshCallbackHandler>.Instance);
        var addTargetStore = new FakeTaskAddTargetStore();
        var addFromListService = new AddTaskFromListService(
            new TaskContentValidator(taskOptions),
            taskAccess,
            _apiClient,
            projectSelectionService,
            _messageSender,
            taskListRefresher,
            _viewStore,
            addTargetStore,
            NullLogger<AddTaskFromListService>.Instance);
        var tasksAddHandler = new TasksAddCallbackHandler(
            _bindingRepository,
            _repository,
            addTargetStore,
            _messageSender,
            NullLogger<TasksAddCallbackHandler>.Instance);
        var completeTaskHandler = new CompleteTaskCallbackHandler(
            _viewStore,
            taskAccess,
            _apiClient,
            renderer,
            taskListRefresher,
            _messageSender,
            NullLogger<CompleteTaskCallbackHandler>.Instance);
        var projectSelectionHandler = new ProjectSelectionCallbackHandler(
            projectSelectionService,
            _messageSender,
            NullLogger<ProjectSelectionCallbackHandler>.Instance);
        var callbackDispatcher = new CallbackDispatcher(
            _messageSender,
            unlinkHandler,
            tasksPageHandler,
            tasksRefreshHandler,
            tasksAddHandler,
            completeTaskHandler,
            projectSelectionHandler,
            NullLogger<CallbackDispatcher>.Instance);
        var stateGuard = new DialogStateGuard(
            _requestRepository,
            _bindingRepository,
            _repository,
            addTargetStore,
            addFromListService,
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

        await _sut.RouteMessageAsync(profile, "/start", null, CancellationToken.None);

        await _userLock.Received(1).AcquireAsync(TelegramUserId.From(55), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteMessageAsync_RegistersUser_BeforeDispatch()
    {
        var profile = CreateProfile(55);

        await _sut.RouteMessageAsync(profile, "/start", null, CancellationToken.None);

        await _repository.Received(1).GetByTelegramUserIdAsync(TelegramUserId.From(55), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteMessageAsync_ForwardsStartToSender()
    {
        await _sut.RouteMessageAsync(CreateProfile(55), "/start", null, CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(55),
            Arg.Is<string>(text => text.Contains("/help")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RouteMessageAsync_RoutesUnknownTextToFallback()
    {
        await _sut.RouteMessageAsync(CreateProfile(55), "неизвестный текст", null, CancellationToken.None);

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

        await _sut.RouteMessageAsync(CreateProfile(55), "/help", null, cts.Token);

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