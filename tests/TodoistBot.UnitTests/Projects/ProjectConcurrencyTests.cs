namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.Results;
using TodoistBot.UnitTests.Tasks;

/// <summary>FR-022/SC-008: согласованность; last-wins; no duplicate; per-user (Principle III). Serialization via per-user lock (UpdateRouter).</summary>
public sealed class ProjectConcurrencyTests
{
    [Fact]
    public async Task SequentialSelections_LastWins()
    {
        var context = new TaskTestContext();
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject>
            {
                new("inbox", "Inbox", true), new("p1", "A", false), new("p2", "B", false),
            }));

        await context.ProjectSelection.SelectProjectAsync(context.Profile().TelegramUserId, "p1", CancellationToken.None);
        await context.ProjectSelection.SelectProjectAsync(context.Profile().TelegramUserId, "p2", CancellationToken.None);

        context.User.SelectedProjectId.Should().Be("p2");
    }

    [Fact]
    public async Task ResetAfterSelect_LastWins_Null()
    {
        var context = new TaskTestContext();
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true), new("p1", "A", false) }));

        await context.ProjectSelection.SelectProjectAsync(context.Profile().TelegramUserId, "p1", CancellationToken.None);
        await context.ProjectSelection.ResetProjectAsync(context.Profile().TelegramUserId, CancellationToken.None);

        context.User.SelectedProjectId.Should().BeNull();
    }

    [Fact]
    public async Task ConcurrentSelection_OneUser_DoesNotAffectOther()
    {
        var a = new TaskTestContext();
        var b = new TaskTestContext();
        a.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("p1", "A", false) }));
        b.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("p1", "A", false) }));

        await a.ProjectSelection.SelectProjectAsync(a.Profile().TelegramUserId, "p1", CancellationToken.None);
        b.User.SelectedProjectId.Should().BeNull();
    }
}
