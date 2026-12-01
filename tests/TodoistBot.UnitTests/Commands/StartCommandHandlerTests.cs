namespace TodoistBot.UnitTests.Commands;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Start;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;

public sealed class StartCommandHandlerTests
{
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly StartCommandHandler _sut;

    public StartCommandHandlerTests()
    {
        _sut = new StartCommandHandler(
            _messageSender,
            _bindingRepository,
            NullLogger<StartCommandHandler>.Instance);
    }

    [Theory]
    [InlineData("/start")]
    [InlineData("/START")]
    [InlineData("/start@SomeBot")]
    public void CanHandle_RecognizesStartCommand(string text)
    {
        var context = CreateContext(text);

        _sut.CanHandle(context).Should().BeTrue();
    }

    [Fact]
    public void CanHandle_IgnoresOtherInput()
    {
        _sut.CanHandle(CreateContext("/help")).Should().BeFalse();
        _sut.CanHandle(CreateContext("привет")).Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_GreetsUserByName()
    {
        var context = CreateContext("/start", firstName: "Максим");

        var result = await _sut.HandleAsync(context, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Максим")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ReportsTodoistNotLinked()
    {
        var context = CreateContext("/start", firstName: "Максим");

        await _sut.HandleAsync(context, CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("не привязан")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_UsesFallbackName_WhenFirstNameMissing()
    {
        var context = CreateContext("/start", firstName: null);

        await _sut.HandleAsync(context, CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("друг")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ReportsActiveBinding()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                Id = 1,
                UserId = 1,
                DisplayName = "Мой аккаунт",
                Status = TodoistBindingStatus.Active,
            });

        await _sut.HandleAsync(CreateContext("/start"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Мой аккаунт") && text.Contains("привязан")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ActiveBinding_MentionsTasksFormatAndOrder()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                Id = 1,
                UserId = 1,
                DisplayName = "Мой аккаунт",
                Status = TodoistBindingStatus.Active,
            });

        await _sut.HandleAsync(CreateContext("/start"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("⬜") && text.Contains("новые выше") && text.Contains("жирн") && text.Contains("отступ")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ActiveBinding_MentionsNavigationRefreshAndCompactDue()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                Id = 1,
                UserId = 1,
                DisplayName = "Мой аккаунт",
                Status = TodoistBindingStatus.Active,
            });

        await _sut.HandleAsync(CreateContext("/start"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Назад") && text.Contains("Показать ещё") && text.Contains("Обновить") && text.Contains("компактно")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ActiveBinding_MentionsAddCommandCleanup()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                Id = 1,
                UserId = 1,
                DisplayName = "Мой аккаунт",
                Status = TodoistBindingStatus.Active,
            });

        await _sut.HandleAsync(CreateContext("/start"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("/add") && text.Contains("удаляется") && text.Contains("обновляется")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ActiveBinding_MentionsAddButton()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                Id = 1,
                UserId = 1,
                DisplayName = "Мой аккаунт",
                Status = TodoistBindingStatus.Active,
            });

        await _sut.HandleAsync(CreateContext("/start"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("➕ Добавить") && text.Contains("/cancel")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ReportsInvalidBinding()
    {
        _bindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(new TodoistBinding
            {
                Id = 1,
                UserId = 1,
                DisplayName = "Мой аккаунт",
                Status = TodoistBindingStatus.Invalid,
            });

        await _sut.HandleAsync(CreateContext("/start"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("недействительна")),
            Arg.Any<CancellationToken>());
    }

    private static CommandContext CreateContext(string? text, string? firstName = "Иван")
    {
        var user = new User
        {
            Id = 1,
            TelegramUserId = 42,
            FirstName = firstName,
            Username = "ivan",
        };

        return new CommandContext(TelegramUserId.From(42), text, user);
    }
}