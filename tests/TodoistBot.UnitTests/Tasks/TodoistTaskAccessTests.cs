namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class TodoistTaskAccessTests
{
    [Fact]
    public async Task Execute_WithoutBinding_ReturnsNotLinked()
    {
        var context = new TaskTestContext();
        context.BindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBot.Domain.Entities.TodoistBinding?)null);

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            (_, _) => Task.FromResult(Result.Success(true)),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.NotLinked.Code);
    }

    [Fact]
    public async Task Execute_WithInvalidBinding_ReturnsRelinkRequired()
    {
        var context = new TaskTestContext(activeBinding: false);

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            (_, _) => Task.FromResult(Result.Success(true)),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.RelinkRequired.Code);
    }

    [Fact]
    public async Task Execute_ReturnsContextAndOperationValue()
    {
        var context = new TaskTestContext();

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            (access, _) => Task.FromResult(Result.Success(access.AccessToken)),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Value.Should().Be("access");
        result.Value.Context.TodoistUserId.Should().Be("todoist-account");
    }

    [Fact]
    public async Task Execute_On401_RefreshesAndRetriesOnce()
    {
        var context = new TaskTestContext();
        var calls = 0;
        context.OAuthClient
            .RefreshAsync("refresh", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistTokenSet(
                "new-access",
                "new-refresh",
                context.TimeProvider.UtcNow.AddHours(1),
                "data:read_write")));

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            (access, _) =>
            {
                calls++;
                return Task.FromResult(access.AccessToken == "access"
                    ? Result.Failure<bool>(TodoistErrors.Unauthorized)
                    : Result.Success(true));
            },
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        calls.Should().Be(2);
        await context.OAuthClient.Received(1).RefreshAsync("refresh", Arg.Any<CancellationToken>());
        context.Binding.Status.Should().Be(TodoistBindingStatus.Active);
    }

    [Fact]
    public async Task Execute_On401WithRefreshFailure_MarksBindingInvalid()
    {
        var context = new TaskTestContext();
        context.OAuthClient
            .RefreshAsync("refresh", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTokenSet>(TodoistErrors.RelinkRequired));

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            (_, _) => Task.FromResult(Result.Failure<bool>(TodoistErrors.Unauthorized)),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.RelinkRequired.Code);
        context.Binding.Status.Should().Be(TodoistBindingStatus.Invalid);
    }

    [Fact]
    public async Task Execute_OnSecond401_InvalidatesBinding()
    {
        var context = new TaskTestContext();
        var calls = 0;
        context.OAuthClient
            .RefreshAsync("refresh", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TodoistTokenSet(
                "new-access",
                "new-refresh",
                context.TimeProvider.UtcNow.AddHours(1),
                "data:read_write")));

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            (_, _) =>
            {
                calls++;
                return Task.FromResult(Result.Failure<bool>(TodoistErrors.Unauthorized));
            },
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.RelinkRequired.Code);
        calls.Should().Be(2);
        context.Binding.Status.Should().Be(TodoistBindingStatus.Invalid);
        await context.OAuthClient.Received(1).RefreshAsync("refresh", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_On403_DoesNotRefresh()
    {
        var context = new TaskTestContext();

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            (_, _) => Task.FromResult(Result.Failure<bool>(TaskErrors.InsufficientScope)),
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TaskErrors.InsufficientScope.Code);
        await context.OAuthClient.DidNotReceive().RefreshAsync(
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Execute_WhenOverallTimeout_ReturnsOperationTimeout()
    {
        var context = new TaskTestContext();
        context.TaskOptions.OverallTimeoutSeconds = 1;

        var result = await context.Access.ExecuteAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            async (_, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
                return Result.Success(true);
            },
            CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TaskErrors.OperationTimeoutCode);
    }
}
