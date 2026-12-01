namespace TodoistBot.UnitTests.Todoist;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Link;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

public sealed class LinkCommandHandlerTests
{
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly ITodoistAuthorizationRequestRepository _requestRepository =
        Substitute.For<ITodoistAuthorizationRequestRepository>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly TestTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly StartTodoistAuthorizationService _service;
    private readonly LinkCommandHandler _handler;

    public LinkCommandHandlerTests()
    {
        var options = Options.Create(new TodoistOptions
        {
            ClientId = "client-id",
            ClientSecret = "client-secret",
            RedirectUri = "http://localhost:5264/todoist/oauth/callback",
            Scopes = "data:read_write",
        });

        _service = new StartTodoistAuthorizationService(
            _bindingRepository,
            _requestRepository,
            _userRepository,
            _messageSender,
            options,
            _timeProvider,
            NullLogger<StartTodoistAuthorizationService>.Instance);

        _handler = new LinkCommandHandler(_service, NullLogger<LinkCommandHandler>.Instance);
    }

    [Fact]
    public void CanHandle_RecognizesLink()
    {
        _handler.CanHandle(CreateContext("/link")).Should().BeTrue();
        _handler.CanHandle(CreateContext("/status")).Should().BeFalse();
    }

    [Fact]
    public async Task Start_WhenNotLinked_IssuesOneTimeUrlAndMovesToAwaitingAuthorization()
    {
        var context = CreateContext("/link");

        var result = await _handler.HandleAsync(context, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        context.User.State.Should().Be(DialogState.AwaitingTodoistAuthorization);

        await _requestRepository.Received(1).ReplaceForUserAsync(
            context.User.Id,
            Arg.Is<string>(hash => hash.Length == 64),
            _timeProvider.UtcNow,
            _timeProvider.UtcNow.AddMinutes(10),
            Arg.Any<CancellationToken>());

        await _messageSender.Received(1).SendTextWithUrlButtonAsync(
            context.TelegramUserId,
            Arg.Is<string>(text => text.Contains("/cancel")),
            LinkMessages.ButtonText,
            Arg.Is<string>(url =>
                url.Contains("client_id=client-id", StringComparison.Ordinal)
                && url.Contains("scope=data%3Aread_write", StringComparison.Ordinal)
                && url.Contains("state=", StringComparison.Ordinal)
                && url.Contains("redirect_uri=", StringComparison.Ordinal)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_WhenAlreadyActive_DoesNotIssueNewLink()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                UserId = 1,
                DisplayName = "Аккаунт",
                Status = TodoistBindingStatus.Active,
            });

        var context = CreateContext("/link");

        await _handler.HandleAsync(context, CancellationToken.None);

        await _requestRepository.DidNotReceive().ReplaceForUserAsync(
            Arg.Any<int>(),
            Arg.Any<string>(),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());

        context.User.State.Should().Be(DialogState.None);
        await _messageSender.Received(1).SendTextAsync(
            context.TelegramUserId,
            Arg.Is<string>(text => text.Contains("уже привязан")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_WhenBindingInvalid_AllowsRelink()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                UserId = 1,
                DisplayName = "Аккаунт",
                Status = TodoistBindingStatus.Invalid,
            });

        var context = CreateContext("/link");

        await _handler.HandleAsync(context, CancellationToken.None);

        context.User.State.Should().Be(DialogState.AwaitingTodoistAuthorization);
        await _requestRepository.Received(1).ReplaceForUserAsync(
            Arg.Any<int>(),
            Arg.Any<string>(),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<DateTimeOffset>(),
            Arg.Any<CancellationToken>());
    }

    private static CommandContext CreateContext(string text)
        => new(
            TelegramUserId.From(42),
            text,
            new User
            {
                Id = 1,
                TelegramUserId = 42,
                FirstName = "Иван",
            });
}