namespace TodoistBot.UnitTests.Routing;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Tasks.Add;
using TodoistBot.Application.Todoist.Tasks.Common;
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
    private readonly ITaskAddTargetStore _addTargetStore = Substitute.For<ITaskAddTargetStore>();
    private readonly IAddTaskFromListHandler _addFromList = Substitute.For<IAddTaskFromListHandler>();
    private readonly ITelegramMessageSender _messageSender = Substitute.For<ITelegramMessageSender>();
    private readonly DialogStateGuard _guard;

    public DialogStateGuardTests()
    {
        _guard = new DialogStateGuard(
            _requestRepository,
            _bindingRepository,
            _userRepository,
            _addTargetStore,
            _addFromList,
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
        var context = CreateContext("текст", (DialogState)99);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().NotBeNull();
        context.User.State.Should().Be(DialogState.None);
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("Состояние диалога")),
            Arg.Any<CancellationToken>());
    }

    // ===== Фича 011: режим добавления задачи из списка =====

    [Fact]
    public async Task AwaitingTaskText_Text_DelegatesToAddFromListService()
    {
        var context = CreateContext("купить молоко", DialogState.AwaitingTaskText);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().NotBeNull();
        context.User.State.Should().Be(DialogState.AwaitingTaskText);
        await _addFromList.Received(1).HandleAsync(context, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingTaskText_Cancel_ClearsTargetAndResetsState()
    {
        var context = CreateContext("/cancel", DialogState.AwaitingTaskText);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().NotBeNull();
        context.User.State.Should().Be(DialogState.None);
        await _addTargetStore.Received(1).ClearAsync(context.TelegramUserId, Arg.Any<CancellationToken>());
        await _messageSender.Received(1).SendTextAsync(
            TelegramUserId.From(42),
            Arg.Is<string>(text => text.Contains("отменено")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AwaitingTaskText_OtherCommand_ResetsAndContinues()
    {
        var context = CreateContext("/help", DialogState.AwaitingTaskText);

        var result = await _guard.HandleAsync(context, CancellationToken.None);

        result.Should().BeNull();
        context.User.State.Should().Be(DialogState.None);
        await _addTargetStore.Received(1).ClearAsync(context.TelegramUserId, Arg.Any<CancellationToken>());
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