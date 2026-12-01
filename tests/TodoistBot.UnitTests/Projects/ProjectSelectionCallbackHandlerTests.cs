namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.Results;
using TodoistBot.UnitTests.Tasks;

public sealed class ProjectSelectionCallbackHandlerTests
{
    private static ProjectSelectionCallbackHandler Create(TaskTestContext context)
        => new(context.ProjectSelection, context.Sender, NullLogger<ProjectSelectionCallbackHandler>.Instance);

    [Fact]
    public async Task CanHandle_ProjectPrefix()
    {
        ProjectSelectionCallbackHandler.CanHandle(ProjectCallbackData.Inbox).Should().BeTrue();
        ProjectSelectionCallbackHandler.CanHandle("td:project:select:p1").Should().BeTrue();
        ProjectSelectionCallbackHandler.CanHandle("td:tasks:more").Should().BeFalse();
    }

    [Fact]
    public async Task Select_SavesAndConfirms()
    {
        var context = new TaskTestContext();
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("p1", "Работа", false) }));
        var handler = Create(context);

        await handler.HandleAsync(context.Profile(), context.Callback(ProjectCallbackData.BuildSelect("p1")), CancellationToken.None);

        context.User.SelectedProjectId.Should().Be("p1");
        await context.Sender.Received(1).SendTextAsync(
            context.Profile().TelegramUserId,
            Arg.Is<string>(t => t.Contains("Работа")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reset_ResetsSelectionAndConfirms()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));
        var handler = Create(context);

        await handler.HandleAsync(context.Profile(), context.Callback(ProjectCallbackData.Reset), CancellationToken.None);

        context.User.SelectedProjectId.Should().BeNull();
        await context.Sender.Received(1).SendTextAsync(
            context.Profile().TelegramUserId,
            ProjectMessages.ResetConfirmation,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Inbox_ResetsSelection()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));
        var handler = Create(context);

        await handler.HandleAsync(context.Profile(), context.Callback(ProjectCallbackData.Inbox), CancellationToken.None);

        context.User.SelectedProjectId.Should().BeNull();
    }

    [Fact]
    public async Task Noop_DoesNothing()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        var handler = Create(context);

        await handler.HandleAsync(context.Profile(), context.Callback(ProjectCallbackData.Noop), CancellationToken.None);

        context.User.SelectedProjectId.Should().Be("p1");
        await context.UserRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UnknownProjectCallback_NoStateChange()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        var handler = Create(context);

        var result = await handler.HandleAsync(context.Profile(), context.Callback("td:project:weird"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        context.User.SelectedProjectId.Should().Be("p1");
        await context.Sender.Received(1).AnswerCallbackAsync(
            Arg.Any<string>(),
            ProjectErrors.ProjectCallbackInvalid.Message,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Select_UnavailableProject_NoStateChange()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = null;
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(new List<TodoistProject> { new("inbox", "Inbox", true) }));
        var handler = Create(context);

        await handler.HandleAsync(context.Profile(), context.Callback(ProjectCallbackData.BuildSelect("nope")), CancellationToken.None);

        context.User.SelectedProjectId.Should().BeNull();
        await context.Sender.Received(1).AnswerCallbackAsync(
            Arg.Any<string>(),
            ProjectErrors.ProjectUnavailable.Message,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Page_EditsKeyboard_DoesNotLoseSelection()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        var projects = Enumerable.Range(1, 20).Select(i => new TodoistProject("p" + i, "Проект " + i, false)).ToList();
        projects.Insert(0, new TodoistProject("inbox", "Inbox", true));
        projects.Add(new TodoistProject("p1", "Работа", false)); // p1 renamed/dup? renderer picks by id
        context.ApiClient.GetProjectsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<TodoistProject>>(projects));
        var handler = Create(context);

        await handler.HandleAsync(context.Profile(), context.Callback(ProjectCallbackData.BuildPage(2)), CancellationToken.None);

        await context.Sender.Received(1).TryEditTextWithKeyboardAsync(
            context.Profile().TelegramUserId,
            Arg.Any<int>(),
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<IReadOnlyList<TelegramButton>>>(),
            Arg.Any<CancellationToken>());
        context.User.SelectedProjectId.Should().Be("p1");
    }
}
