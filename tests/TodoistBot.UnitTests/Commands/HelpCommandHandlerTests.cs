namespace TodoistBot.UnitTests.Commands;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Commands.Help;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

public sealed class HelpCommandHandlerTests
{
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly HelpCommandHandler _sut;

    public HelpCommandHandlerTests()
    {
        _sut = new HelpCommandHandler(_messageSender, NullLogger<HelpCommandHandler>.Instance);
    }

    [Fact]
    public void CanHandle_RecognizesHelpCommand()
    {
        _sut.CanHandle(CreateContext("/help")).Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_ListsAvailableCommands()
    {
        var result = await _sut.HandleAsync(CreateContext("/help"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("/start") && text.Contains("/help")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_TasksHelpMentionsCheckboxAndBold()
    {
        await _sut.HandleAsync(CreateContext("/help"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("⬜") && text.Contains("жирн") && text.Contains("новые выше") && text.Contains("отступ")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_TasksHelpMentionsNavigationRefreshAndCompactDue()
    {
        await _sut.HandleAsync(CreateContext("/help"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("Назад") && text.Contains("Показать ещё") && text.Contains("Обновить") && text.Contains("компактно")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_AddHelpMentionsCommandCleanupAndListRefresh()
    {
        await _sut.HandleAsync(CreateContext("/help"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("/add") && text.Contains("удаляется") && text.Contains("обновляется")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_TasksHelpMentionsAddButton()
    {
        await _sut.HandleAsync(CreateContext("/help"), CancellationToken.None);

        await _messageSender.Received(1).SendTextAsync(
            Arg.Any<TelegramUserId>(),
            Arg.Is<string>(text => text.Contains("➕ Добавить") && text.Contains("/cancel")),
            Arg.Any<CancellationToken>());
    }

    private static CommandContext CreateContext(string text)
        => new(TelegramUserId.From(7), text, new User { Id = 1, TelegramUserId = 7 });
}
