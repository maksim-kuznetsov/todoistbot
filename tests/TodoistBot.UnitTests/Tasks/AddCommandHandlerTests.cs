namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Application.Todoist.Tasks.Add;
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

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("/link")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_WithInvalidBinding_OffersRelink()
    {
        var context = new TaskTestContext(activeBinding: false);

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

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
            Arg.Is<string>(text => text.Contains("текст задачи")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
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
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_Success_ConfirmsTitleAndLink_NoSelection_GoesToInbox()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync("access", "купить молоко", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "купить молоко")));

        await context.AddHandler.HandleAsync(context.Context("/add купить молоко"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            "access",
            "купить молоко",
            null,
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("купить молоко") && text.Contains("Входящих")),
            AddMessages.ButtonText,
            "https://app.todoist.com/app/task/task-id",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_SelectedProject_CreatesInProject()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1"; // data-model.md User.SelectedProjectId
        context.ApiClient
            .GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject>
            {
                new("inbox", "Inbox", true),
                new("p1", "Работа", false),
            }));
        context.ApiClient
            .CreateTaskAsync("access", "купить молоко", "p1", Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "купить молоко", projectId: "p1")));

        await context.AddHandler.HandleAsync(context.Context("/add купить молоко"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync("access", "купить молоко", "p1", Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextWithUrlButtonAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Работа")),
            AddMessages.ButtonText,
            "https://app.todoist.com/app/task/task-id",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_UnavailableSelectedProject_DoesNotCreateTaskAndNoSilentInbox()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "gone";
        context.ApiClient
            .GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));

        await context.AddHandler.HandleAsync(context.Context("/add купить молоко"), CancellationToken.None);

        await context.ApiClient.DidNotReceive().CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("недоступен") && text.Contains("/project")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_SlashText_IsSentAsTaskContent()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync("access", "/help - не команда", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(TaskTestContext.Task("task-id", "/help - не команда")));

        await context.AddHandler.HandleAsync(
            context.Context("/add /help - не команда"),
            CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            "access",
            "/help - не команда",
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_RateLimited_ShowsFriendlyMessage()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TodoistErrors.RateLimited));

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("Слишком")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Add_Timeout_ReportsUncertainResultWithoutRetry()
    {
        var context = new TaskTestContext();
        context.ApiClient
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TaskErrors.CreationUncertain));

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.ApiClient.Received(1).CreateTaskAsync(
            Arg.Any<string>(),
            Arg.Any<string>(),
            Arg.Any<string?>(),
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
            .CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<TodoistTask>(TaskErrors.InsufficientScope));

        await context.AddHandler.HandleAsync(context.Context("/add тест"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            TelegramUserId.From(TaskTestContext.TelegramUserIdValue),
            Arg.Is<string>(text => text.Contains("прав") && text.Contains("/link")),
            Arg.Any<CancellationToken>());
    }
}
