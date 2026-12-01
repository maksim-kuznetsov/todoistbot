namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.UnitTests.Tasks;

public sealed class ProjectBindingTests
{
    [Fact]
    public async Task NotLinked_NoTodoistCall_Link()
    {
        var context = new TaskTestContext();
        context.BindingRepository.GetByTelegramUserIdAsync(Arg.Any<TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns((TodoistBinding?)null);
        var handler = new ProjectCommandHandler(context.ProjectSelection, context.Sender, NullLogger<ProjectCommandHandler>.Instance);

        await handler.HandleAsync(context.Context("/project"), CancellationToken.None);

        await context.ApiClient.DidNotReceive().GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await context.Sender.Received(1).SendTextAsync(
            context.Context("/project").TelegramUserId,
            Arg.Is<string>(t => t.Contains("/link")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InvalidBinding_RelinkRequired()
    {
        var context = new TaskTestContext(activeBinding: false);
        var handler = new ProjectCommandHandler(context.ProjectSelection, context.Sender, NullLogger<ProjectCommandHandler>.Instance);

        await handler.HandleAsync(context.Context("/project"), CancellationToken.None);

        await context.Sender.Received(1).SendTextAsync(
            context.Context("/project").TelegramUserId,
            Arg.Is<string>(t => t.Contains("/link")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListUnavailable_DoesNotLoseSelection()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<TodoistProject>>(new Error("tasks.list_unavailable", "x")));

        var selectionKept = context.User.SelectedProjectId;
        var handler = new ProjectCommandHandler(context.ProjectSelection, context.Sender, NullLogger<ProjectCommandHandler>.Instance);
        await handler.HandleAsync(context.Context("/project"), CancellationToken.None);

        context.User.SelectedProjectId.Should().Be(selectionKept);
    }
}
