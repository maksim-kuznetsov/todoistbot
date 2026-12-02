namespace TodoistBot.UnitTests.Tasks;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Application.Todoist.Tasks.Complete;
using TodoistBot.Application.Todoist.Tasks.List;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

/// <summary>Общий контекст юнит-тестов срезов задач.</summary>
internal sealed class TaskTestContext
{
    public const long TelegramUserIdValue = 42;
    public const int MessageId = 777;

    public TaskTestContext(bool activeBinding = true)
    {
        Binding = CreateBinding(activeBinding, TimeProvider.UtcNow);
        User = new User
        {
            Id = 1,
            TelegramUserId = TelegramUserIdValue,
            FirstName = "Тест",
            State = DialogState.None,
        };

        BindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(Binding);

        TokenProtector.UnprotectAccess("protected-access").Returns("access");
        TokenProtector.UnprotectRefresh("protected-refresh").Returns("refresh");
        TokenProtector.ProtectAccess(Arg.Any<string>()).Returns(call => "protected-" + call.Arg<string>());
        TokenProtector.ProtectRefresh(Arg.Any<string>()).Returns(call => "protected-" + call.Arg<string>());

        Sender.SendTextWithKeyboardAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
                Arg.Any<CancellationToken>())
            .Returns(new TelegramSentMessage(MessageId));
        Sender.TryEditTextWithKeyboardAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        Sender.SendRichMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<TelegramRichMessage>(),
                Arg.Any<TelegramRichFallback>(),
                Arg.Any<CancellationToken>())
            .Returns(new TelegramSentMessage(MessageId));
        Sender.TryEditRichMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<TelegramRichMessage>(),
                Arg.Any<TelegramRichFallback>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        Sender.TryDeleteMessageAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        TokenManager = new TodoistTokenManager(
            BindingRepository,
            OAuthClient,
            TokenProtector,
            Options.Create(TodoistOptions),
            TimeProvider,
            NullLogger<TodoistTokenManager>.Instance);

        Access = new TodoistTaskAccess(
            BindingRepository,
            TokenManager,
            Options.Create(TaskOptions),
            NullLogger<TodoistTaskAccess>.Instance);
        Renderer = new TaskListRenderer(Options.Create(TaskOptions));
        Validator = new TaskContentValidator(Options.Create(TaskOptions));

        UserRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(User);

        ApiClient
            .GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));
        ApiClient
            .GetActiveTasksAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistTask>>(new List<TodoistTask>()));
        ApiClient
            .CloseTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        ApiClient
            .ReopenTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        ProjectSelection = new ProjectSelectionService(Access, ApiClient, UserRepository, NullLogger<ProjectSelectionService>.Instance);

        Loader = new TaskListLoader(ApiClient, Renderer, ProjectSelection, NullLogger<TaskListLoader>.Instance);

        Refresher = new TaskListRefresher(
            ViewStore,
            Access,
            Loader,
            Renderer,
            Sender,
            TimeProvider,
            Options.Create(TaskOptions),
            NullLogger<TaskListRefresher>.Instance);
        AddFromListService = new AddTaskFromListService(
            Validator,
            Access,
            ApiClient,
            ProjectSelection,
            Sender,
            Refresher,
            ViewStore,
            AddTargetStore,
            NullLogger<AddTaskFromListService>.Instance);
        AddCallbackHandler = new TasksAddCallbackHandler(
            BindingRepository,
            UserRepository,
            AddTargetStore,
            Sender,
            NullLogger<TasksAddCallbackHandler>.Instance);
        AddHandler = new AddCommandHandler(
            Validator,
            Access,
            ApiClient,
            ProjectSelection,
            Sender,
            Refresher,
            NullLogger<AddCommandHandler>.Instance);
        TasksHandler = new TasksCommandHandler(
            Access,
            Loader,
            ViewStore,
            Renderer,
            Sender,
            TimeProvider,
            NullLogger<TasksCommandHandler>.Instance);
        PageHandler = new TasksPageCallbackHandler(
            ViewStore,
            Access,
            Renderer,
            Refresher,
            Sender,
            Options.Create(TaskOptions),
            NullLogger<TasksPageCallbackHandler>.Instance);
        RefreshHandler = new TasksRefreshCallbackHandler(
            ViewStore,
            Refresher,
            Sender,
            NullLogger<TasksRefreshCallbackHandler>.Instance);
        CompleteHandler = new CompleteTaskCallbackHandler(
            ViewStore,
            Access,
            ApiClient,
            Renderer,
            Refresher,
            Sender,
            NullLogger<CompleteTaskCallbackHandler>.Instance);
    }

    public ITodoistBindingRepository BindingRepository { get; } = Substitute.For<ITodoistBindingRepository>();

    public ITodoistOAuthClient OAuthClient { get; } = Substitute.For<ITodoistOAuthClient>();

    public ITodoistTokenProtector TokenProtector { get; } = Substitute.For<ITodoistTokenProtector>();

    public ITodoistApiClient ApiClient { get; } = Substitute.For<ITodoistApiClient>();

    public IUserRepository UserRepository { get; } = Substitute.For<IUserRepository>();

    public ProjectSelectionService ProjectSelection { get; private set; } = null!;

    public TaskListLoader Loader { get; private set; } = null!;

    public TaskListRefresher Refresher { get; private set; } = null!;

    public AddTaskFromListService AddFromListService { get; private set; } = null!;

    public TasksAddCallbackHandler AddCallbackHandler { get; private set; } = null!;

    public ITelegramMessageSender Sender { get; } = Substitute.For<ITelegramMessageSender>();

    public FakeTaskListViewStore ViewStore { get; } = new();

    public FakeTaskAddTargetStore AddTargetStore { get; } = new();

    public TestTimeProvider TimeProvider { get; } = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    public TodoistOptions TodoistOptions { get; } = new()
    {
        ClientId = "id",
        ClientSecret = "secret",
        RedirectUri = "http://localhost/callback",
        RefreshSkewSeconds = 300,
    };

    public TaskManagementOptions TaskOptions { get; } = new();

    public User User { get; }

    public TodoistBinding Binding { get; }

    public TodoistTokenManager TokenManager { get; }

    public TodoistTaskAccess Access { get; }

    public TaskListRenderer Renderer { get; }

    public TaskContentValidator Validator { get; }

    public AddCommandHandler AddHandler { get; }

    public TasksCommandHandler TasksHandler { get; }

    public TasksPageCallbackHandler PageHandler { get; }

    public TasksRefreshCallbackHandler RefreshHandler { get; }

    public CompleteTaskCallbackHandler CompleteHandler { get; }

    public CommandContext Context(string? text, long? messageId = null)
        => new(TelegramUserId.From(TelegramUserIdValue), text, User, messageId);

    public TelegramUserProfile Profile()
        => new(TelegramUserId.From(TelegramUserIdValue), "tester", "Тест");

    public TelegramCallback Callback(string data)
        => new("callback-id", data, MessageId);

    public static TodoistTask Task(
        string id,
        string content = "Задача",
        string? projectId = null,
        int priority = 1,
        TodoistDue? due = null,
        bool checkedValue = false,
        DateTimeOffset? addedAt = null,
        string? parentId = null)
        => new(id, content, projectId, priority, due, checkedValue, IsDeleted: false, AddedAt: addedAt, ParentId: parentId);

    public static TaskListItem Item(
        string id,
        string title = "Задача",
        int prioritySortKey = 4,
        DateTime? dueSortKey = null,
        bool isCompleted = false,
        int depth = 0)
        => new(
            id,
            title,
            dueSortKey is null ? "Без срока" : "01.12.2026",
            dueSortKey,
            prioritySortKey <= 2,
            prioritySortKey,
            isCompleted,
            depth);

    private static TodoistBinding CreateBinding(bool active, DateTimeOffset now)
        => new()
        {
            Id = 1,
            UserId = 1,
            TodoistUserId = "todoist-account",
            DisplayName = "Тестовый аккаунт",
            AccessTokenProtected = "protected-access",
            RefreshTokenProtected = "protected-refresh",
            AccessTokenExpiresAtUtc = now.AddHours(2),
            GrantedScopes = "data:read_write",
            LinkedAtUtc = now.AddDays(-1),
            LastValidatedAtUtc = now,
            Status = active ? TodoistBindingStatus.Active : TodoistBindingStatus.Invalid,
            Version = 1,
        };
}
