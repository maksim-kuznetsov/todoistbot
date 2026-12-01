namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.Results;
using TodoistBot.UnitTests.Tasks;

public sealed class ProjectResetTests
{
    [Fact]
    public async Task Reset_SetsNull_Confirmation_Idempotent()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));

        var first = await context.ProjectSelection.ResetProjectAsync(context.Profile().TelegramUserId, CancellationToken.None);
        var second = await context.ProjectSelection.ResetProjectAsync(context.Profile().TelegramUserId, CancellationToken.None);

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue();
        context.User.SelectedProjectId.Should().BeNull();
    }

    [Fact]
    public async Task Reset_DoesNotTouchTasks()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";

        await context.ProjectSelection.ResetProjectAsync(context.Profile().TelegramUserId, CancellationToken.None);

        await context.ApiClient.DidNotReceive().CreateTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        await context.ApiClient.DidNotReceive().CloseTaskAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SelectingInbox_EqualsReset()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));

        await context.ProjectSelection.SelectProjectAsync(context.Profile().TelegramUserId, "inbox", CancellationToken.None);

        context.User.SelectedProjectId.Should().BeNull();
    }

    [Fact]
    public async Task ResetThenAdd_ResolvesInbox()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        await context.ProjectSelection.ResetProjectAsync(context.Profile().TelegramUserId, CancellationToken.None);

        var target = await context.ProjectSelection.ResolveTargetForCreateAsync(context.Profile().TelegramUserId, CancellationToken.None);

        target.IsSuccess.Should().BeTrue();
        target.Value.ProjectId.Should().BeNull();
        target.Value.IsInbox.Should().BeTrue();
    }
}
