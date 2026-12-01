namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

public sealed class AddCommandHandlerTests
{
    [Fact]
    public async Task Add_WithoutBinding_OffersLinkAndDoesNotCallTodoist()
    {
        var context = new TaskTestContext();
        context.BindingRepository
            .GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);

        await context.AddHandler.HandleAsync(context.Context("/add Тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_WithInvalidBinding_OffersRelink()
    {
        var context = new TaskTestContext(activeBinding: false);

        await context.AddHandler.HandleAsync(context.Context("/add Тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("/add")]
    [InlineData("/add   ")]
    public async Task Add_WithoutText_ReturnsHint(string command)
    {
        var context = new TaskTestContext();

        await context.AddHandler.HandleAsync(context.Context(command), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Добавьте текст")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_TooLongText_IsRejectedWithoutTodoistCall()
    {
        var context = new TaskTestContext();
        var text = new string('а', 501);

        await context.AddHandler.HandleAsync(context.Context("/add " + text), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(message => message.Contains("500") && message.Contains("501")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_Success_ConfirmsTitleAndLink()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync("access", "Купить молоко", Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "Купить молоко")));

        await context.AddHandler.HandleAsync(context.Context("/add Купить молоко"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            "access",
            "Купить молоко",
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Купить молоко")),
            "Открыть задачу",
            "https://app.todoist.com/app/task/task-id",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_SlashText_IsSentAsTaskContent()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync("access", "/help — это название", Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "/help — это название")));

        await context.AddHandler.HandleAsync(
            context.Context("/add /help — это название"),
            CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            "access",
            "/help — это название",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_RateLimited_ShowsFriendlyMessage()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TodoistErrors.RateLimited));

        await context.AddHandler.HandleAsync(context.Context("/add Тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Слишком много запросов")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_Timeout_ReportsUncertainResultWithoutRetry()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TaskErrors.CreationUncertain));

        await context.AddHandler.HandleAsync(context.Context("/add Тест"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Не удалось подтвердить")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_InsufficientScope_OffersRelink()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TaskErrors.InsufficientScope));

        await context.AddHandler.HandleAsync(context.Context("/add Тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("не хватает прав") && text.Contains("/link")),
            Arg.Any<CancellationToken>());
    }
}
