namespace TodoistBot.UnitTests.Todoist;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Status;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

public sealed class StatusCommandHandlerTests
{
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly ITodoistOAuthClient _oAuthClient = Substitute.For<ITodoistOAuthClient>();
    private readonly ITodoistApiClient _apiClient = Substitute.For<ITodoistApiClient>();
    private readonly ITodoistTokenProtector _tokenProtector = Substitute.For<ITodoistTokenProtector>();
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly TestTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly StatusCommandHandler _handler;

    public StatusCommandHandlerTests()
    {
        var tokenManager = new TodoistTokenManager(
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

        _handler = new StatusCommandHandler(
            _bindingRepository,
            tokenManager,
            _apiClient,
            _messageSender,
            _timeProvider,
            NullLogger<StatusCommandHandler>.Instance);
    }

    [Fact]
    public async Task Status_WhenNotLinked_ReportsNotLinked()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);

        await _handler.HandleAsync(CreateContext(), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("не привязан")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Status_WhenBindingInvalid_ReportsInvalid()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(CreateBinding(TodoistBindingStatus.Invalid));

        await _handler.HandleAsync(CreateContext(), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("недействительна")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Status_WhenActive_ShowsAccountAndRefreshesName()
    {
        var binding = CreateBinding(TodoistBindingStatus.Active);
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector.UnprotectAccess("protected-access").Returns("access");
        _apiClient
            .GetCurrentUserAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistAccount("todoist-1", "Новое имя")));

        await _handler.HandleAsync(CreateContext(), CancellationToken.None);

        binding.DisplayName.Should().Be("Новое имя");
        await _bindingRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Новое имя") && text.Contains("привязан")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Status_WhenTodoistUnavailable_ShowsLastKnownState()
    {
        var binding = CreateBinding(TodoistBindingStatus.Active);
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector.UnprotectAccess("protected-access").Returns("access");
        _apiClient
            .GetCurrentUserAsync("access", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistAccount>(TodoistErrors.StatusUnavailable));

        await _handler.HandleAsync(CreateContext(), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Не удалось проверить")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Status_WhenUnauthorized_RefreshesAndRetriesOnce()
    {
        var binding = CreateBinding(TodoistBindingStatus.Active);
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(binding);
        _tokenProtector.UnprotectAccess("protected-access").Returns("access");
        _tokenProtector.UnprotectRefresh("protected-refresh").Returns("refresh");
        _tokenProtector.ProtectAccess("new-access").Returns("new-protected-access");
        _tokenProtector.ProtectRefresh("new-refresh").Returns("new-protected-refresh");

        _apiClient
            .GetCurrentUserAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<TodoistAccount>(TodoistErrors.Unauthorized),
                Result.Success(new TodoistAccount("todoist-1", "Аккаунт")));

        _oAuthClient
            .RefreshAsync("refresh", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistTokenSet(
                "new-access",
                "new-refresh",
                _timeProvider.UtcNow.AddHours(1),
                "data:read_write")));

        await _handler.HandleAsync(CreateContext(), CancellationToken.None);

        await _oAuthClient.Received(1).RefreshAsync("refresh", Arg.Any<CancellationToken>());
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Аккаунт")),
            Arg.Any<CancellationToken>());
    }

    private static CommandContext CreateContext()
        => new(
            TelegramUserId.From(42),
            "/status",
            new User
            {
                Id = 1,
                TelegramUserId = 42,
                FirstName = "Иван",
            });

    private TodoistBinding CreateBinding(TodoistBindingStatus status)
        => new()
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
            Status = status,
            Version = 1,
            User = new User { Id = 1, TelegramUserId = 42, FirstName = "Иван" },
        };
}