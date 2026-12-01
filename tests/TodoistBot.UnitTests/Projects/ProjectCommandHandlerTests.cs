namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.Results;
using TodoistBot.UnitTests.Tasks;

public sealed class ProjectCommandHandlerTests
{
    private static ProjectCommandHandler Create(TaskTestContext context)
        => new(context.ProjectSelection, context.Sender, NullLogger<ProjectCommandHandler>.Instance);

    [Fact]
    public async Task CanHandle_Project()
    {
        var context = new TaskTestContext();
        Create(context).CanHandle(context.Context("/project")).Should().BeTrue();
        Create(context).CanHandle(context.Context("/add x")).Should().BeFalse();
    }

    [Fact]
    public async Task Project_ListsOwnProjectsAndCurrent()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject>
            {
                new("inbox", "Inbox", true),
                new("p1", "Работа", false),
            }));
        var handler = Create(context);

        var result = await handler.HandleAsync(context.Context("/project"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await context.Sender.Received(1).SendTextWithKeyboardAsync(
            context.Context("/project").TelegramUserId,
            Arg.Is<string>(t => t.Contains(ProjectMessages.Title) && t.Contains("Работа")),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Project_NotLinked_OffersLink_NoTodoistCall()
    {
        var context = new TaskTestContext();
        context.BindingRepository.GetByTelegramUserIdAsync(Arg.Any<Domain.ValueObjects.TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((Domain.Entities.TodoistBinding?)null);
        var handler = Create(context);

        await handler.HandleAsync(context.Context("/project"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            context.Context("/project").TelegramUserId,
            Arg.Is<string>(t => t.Contains("/link")),
            Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Project_ListUnavailable_KeepsSelection()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TodoistProject>>(new Error("tasks.list_unavailable", "x")));
        var handler = Create(context);

        await handler.HandleAsync(context.Context("/project"), CancellationToken.None);

        context.User.SelectedProjectId.Should().Be("p1");
        await context.Sender.Received(1).SendTextAsync(
            context.Context("/project").TelegramUserId,
            ProjectErrors.ProjectListUnavailable.Message,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BotCommands_HasProject()
    {
        BotCommands.Project.Should().Be("/project");
    }
}
