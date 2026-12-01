namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.Results;
using TodoistBot.UnitTests.Tasks;

public sealed class ProjectSelectionServiceTests
{
    [Fact]
    public async Task GetSelection_NoSelection_ReturnsInbox()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = null; // data-model.md User.SelectedProjectId
        SetupProjects(context, new TodoistProject("inbox", "Inbox", true));

        var result = await context.ProjectSelection.GetSelectionAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.SelectedProjectId.Should().BeNull();
        result.Value.IsInbox.Should().BeTrue();
        result.Value.IsValid.Should().BeTrue();
        result.Value.ProjectName.Should().Be(ProjectMessages.InboxName);
    }

    [Fact]
    public async Task GetSelection_SelectedExistingProject_Valid()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        SetupProjects(context, new TodoistProject("inbox", "Inbox", true), new TodoistProject("p1", "Работа", false));

        var result = await context.ProjectSelection.GetSelectionAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.SelectedProjectId.Should().Be("p1"); // data-model.md User.SelectedProjectId
        result.Value.ProjectId.Should().Be("p1");
        result.Value.ProjectName.Should().Be("Работа");
        result.Value.IsInbox.Should().BeFalse();
        result.Value.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task GetSelection_RenamedProject_StillSelectedById()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        SetupProjects(context, new TodoistProject("p1", "Новое имя", false));

        var result = await context.ProjectSelection.GetSelectionAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.Value.IsValid.Should().BeTrue();
        result.Value.ProjectName.Should().Be("Новое имя");
        result.Value.SelectedProjectId.Should().Be("p1");
    }

    [Fact]
    public async Task GetSelection_SelectedMissingProject_IsValidFalse_NoSilentInbox()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "gone";
        SetupProjects(context, new TodoistProject("inbox", "Inbox", true));

        var result = await context.ProjectSelection.GetSelectionAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.IsValid.Should().BeFalse();
        result.Value.SelectedProjectId.Should().Be("gone");
    }

    [Fact]
    public async Task ResolveTargetForCreate_NoSelection_NoProjectsCall_Inbox()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = null;

        var result = await context.ProjectSelection.ResolveTargetForCreateAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.ProjectId.Should().BeNull();
        result.Value.IsInbox.Should().BeTrue();
        await context.ApiClient.DidNotReceive().GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveTargetForCreate_SelectedProject_ChecksAndReturnsProject()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        SetupProjects(context, new TodoistProject("p1", "Работа", false));

        var result = await context.ProjectSelection.ResolveTargetForCreateAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.ProjectId.Should().Be("p1");
        result.Value.ProjectName.Should().Be("Работа");
        result.Value.IsInbox.Should().BeFalse();
    }

    [Fact]
    public async Task ResolveTargetForCreate_UnavailableProject_Fails_NoSilentInbox()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "gone";
        SetupProjects(context, new TodoistProject("inbox", "Inbox", true));

        var result = await context.ProjectSelection.ResolveTargetForCreateAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(ProjectErrors.ProjectUnavailable.Code);
    }

    [Fact]
    public async Task SelectProject_SavesOnlyIfInOwnList()
    {
        var context = new TaskTestContext();
        SetupProjects(context, new TodoistProject("inbox", "Inbox", true), new TodoistProject("p1", "Работа", false));

        var ok = await context.ProjectSelection.SelectProjectAsync(context.Profile().TelegramUserId, "p1", CancellationToken.None);
        ok.IsSuccess.Should().BeTrue();
        context.User.SelectedProjectId.Should().Be("p1");
        await context.UserRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());

        var bad = await context.ProjectSelection.SelectProjectAsync(context.Profile().TelegramUserId, "foreign", CancellationToken.None);
        bad.IsFailure.Should().BeTrue();
        bad.Error.Code.Should().Be(ProjectErrors.ProjectUnavailable.Code);
        context.User.SelectedProjectId.Should().Be("p1");
    }

    [Fact]
    public async Task SelectInbox_ResetsSelection()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        SetupProjects(context, new TodoistProject("inbox", "Inbox", true));

        var result = await context.ProjectSelection.SelectProjectAsync(context.Profile().TelegramUserId, "inbox", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        context.User.SelectedProjectId.Should().BeNull();
    }

    [Fact]
    public async Task ResetProject_SetsNull()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        SetupProjects(context, new TodoistProject("inbox", "Inbox", true));

        var result = await context.ProjectSelection.ResetProjectAsync(context.Profile().TelegramUserId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        context.User.SelectedProjectId.Should().BeNull();
    }

    [Fact]
    public async Task PerUser_Isolation()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        SetupProjects(context, new TodoistProject("p1", "Работа", false));

        var other = new TaskTestContext();
        other.User.SelectedProjectId = null;
        SetupProjects(other, new TodoistProject("p1", "Работа", false));

        (await context.ProjectSelection.GetSelectedProjectIdAsync(context.Profile().TelegramUserId, CancellationToken.None)).Should().Be("p1");
        (await other.ProjectSelection.GetSelectedProjectIdAsync(other.Profile().TelegramUserId, CancellationToken.None)).Should().BeNull();
    }

    private static void SetupProjects(TaskTestContext context, params TodoistProject[] projects)
        => context.ApiClient
            .GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(projects.ToList()));
}
