namespace TodoistBot.UnitTests.Todoist;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.TestDoubles;

public sealed class UnlinkCommandHandlerTests
{
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly TestTimeProvider _timeProvider = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
    private readonly UnlinkCommandHandler _handler;

    public UnlinkCommandHandlerTests()
    {
        _handler = new UnlinkCommandHandler(
            _bindingRepository,
            _messageSender,
            Options.Create(new TodoistOptions
            {
                ClientId = "id",
                ClientSecret = "secret",
                RedirectUri = "http://localhost/callback",
                UnlinkConfirmationLifetimeMinutes = 10,
            }),
            _timeProvider,
            NullLogger<UnlinkCommandHandler>.Instance);
    }

    [Fact]
    public void CanHandle_RecognizesUnlink()
    {
        _handler.CanHandle(CreateContext("/unlink", new User { Id = 1, TelegramUserId = 42 })).Should().BeTrue();
    }

    [Fact]
    public async Task Unlink_WhenNotLinked_ReportsNothingToUnlink()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);

        var context = CreateContext("/unlink", new User { Id = 1, TelegramUserId = 42 });

        await _handler.HandleAsync(context, CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            context.TelegramUserId,
            Arg.Is<string>(text => text.Contains("отвязывать нечего")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unlink_WhenLinked_RequestsConfirmationAndStoresHashedToken()
    {
        var user = new User { Id = 1, TelegramUserId = 42, State = DialogState.None };
        var binding = new TodoistBinding
        {
            Id = 1,
            UserId = 1,
            DisplayName = "Аккаунт",
            Status = TodoistBindingStatus.Active,
            Version = 1,
            User = user,
        };

        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(binding);

        IReadOnlyList<TelegramButton>? capturedButtons = null;
        _messageSender
            .When(sender => sender.SendTextWithCallbackButtonsAsync(
                Arg.Any<TelegramUserId>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<TelegramButton>>(),
                Arg.Any<CancellationToken>()))
            .Do(call => capturedButtons = call.Arg<IReadOnlyList<TelegramButton>>());

        var context = CreateContext("/unlink", user);

        await _handler.HandleAsync(context, CancellationToken.None);

        user.State.Should().Be(DialogState.AwaitingUnlinkConfirmation);
        binding.UnlinkRequestTokenHash.Should().HaveLength(64);
        binding.UnlinkRequestExpiresAtUtc.Should().Be(_timeProvider.UtcNow.AddMinutes(10));
        capturedButtons.Should().NotBeNull();
        capturedButtons!.Select(button => button.CallbackData).Should().OnlyContain(data => data.StartsWith("td:unlink:"));
        capturedButtons.Should().HaveCount(2);
    }

    private static CommandContext CreateContext(string text, User user)
        => new(TelegramUserId.From(42), text, user);
}