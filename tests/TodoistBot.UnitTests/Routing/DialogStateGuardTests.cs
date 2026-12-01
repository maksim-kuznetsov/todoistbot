namespace TodoistBot.UnitTests.Routing;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;

public sealed class DialogStateGuardTests
{
    private readonly ITodoistAuthorizationRequestRepository _requestRepository =
        Substitute.For<ITodoistAuthorizationRequestRepository>();
    private readonly ITodoistBindingRepository _bindingRepository = Substitute.For<ITodoistBindingRepository>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly DialogStateGuard _guard;

    public DialogStateGuardTests()
    {
        _guard = new DialogStateGuard(
            _requestRepository,
            _bindingRepository,
            _userRepository,
            _messageSender,
            NullLogger<DialogStateGuard>.Instance);
    }

    [Fact]
    public async Task NoneState_DoesNotIntercept()
    {
        var result = await _guard.HandleAsync(CreateContext("обычный текст", DialogState.None), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task NoneState_CancelReportsNothingToCancel()
    {
        var result = await _guard.HandleAsync(CreateContext("/cancel", DialogState.None), CancellationToken.None);

        result.Should().NotBeNull();
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Нечего отменять")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingAuthorization_TextRemindsAboutLink()
    {
        var result = await _guard.HandleAsync(
            CreateContext("случайный текст", DialogState.AwaitingTodoistAuthorization),
            CancellationToken.None);

        result.Should().NotBeNull();
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Завершите привязку")),
            Arg.Any<CancellationToken>());
        await _requestRepository.DidNotReceive().DeleteForUserAsync(
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingAuthorization_OtherKnownCommandCancelsPendingAndContinues()
    {
        var context = CreateContext("/help", DialogState.AwaitingTodoistAuthorization);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().BeNull();
        context.User.State.Should().Be(DialogState.None);
        await _requestRepository.Received(1).DeleteForUserAsync(context.User.Id, Arg.Any<CancellationToken>());
        await _userRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Привязка отменена")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingAuthorization_LinkIsNotCancelledByGuard()
    {
        var context = CreateContext("/link", DialogState.AwaitingTodoistAuthorization);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().BeNull();
        context.User.State.Should().Be(DialogState.AwaitingTodoistAuthorization);
        await _requestRepository.DidNotReceive().DeleteForUserAsync(
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingAuthorization_CancelDeletesPendingAndResetsState()
    {
        var context = CreateContext("/cancel", DialogState.AwaitingTodoistAuthorization);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().NotBeNull();
        context.User.State.Should().Be(DialogState.None);
        await _requestRepository.Received(1).DeleteForUserAsync(context.User.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingUnlink_CancelClearsConfirmationAndResetsState()
    {
        var context = CreateContext("/cancel", DialogState.AwaitingUnlinkConfirmation);
        var binding = new TodoistBinding
        {
            Id = 1,
            UserId = context.User.Id,
            UnlinkRequestTokenHash = "hash",
            UnlinkRequestExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(5),
            Version = 1,
            User = context.User,
        };
        _bindingRepository
            .GetByTelegramUserIdAsync(context.TelegramUserId, Arg.Any<CancellationToken>())
            .Returns(binding);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().NotBeNull();
        binding.UnlinkRequestTokenHash.Should().BeNull();
        binding.UnlinkRequestExpiresAtUtc.Should().BeNull();
        context.User.State.Should().Be(DialogState.None);
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Отвязка отменена")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingAuthorization_AddCancelsPendingAndContinues()
    {
        var context = CreateContext("/add Купить", DialogState.AwaitingTodoistAuthorization);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().BeNull();
        context.User.State.Should().Be(DialogState.None);
        await _requestRepository.Received(1).DeleteForUserAsync(context.User.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingAuthorization_TasksCancelsPendingAndContinues()
    {
        var context = CreateContext("/tasks", DialogState.AwaitingTodoistAuthorization);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().BeNull();
        context.User.State.Should().Be(DialogState.None);
        await _requestRepository.Received(1).DeleteForUserAsync(context.User.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnexpectedState_IsReset()
    {
        var context = CreateContext("текст", DialogState.AwaitingTaskText);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().NotBeNull();
        context.User.State.Should().Be(DialogState.None);
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Состояние диалога")),
            Arg.Any<CancellationToken>());
    }

    private static CommandContext CreateContext(string text, DialogState state)
        => new(
            TelegramUserId.From(42),
            text,
            new User
            {
                Id = 1,
                TelegramUserId = 42,
                FirstName = "Иван",
                State = state,
            });
}