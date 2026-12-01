namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using TodoistBot.Application.Todoist.Projects;

public sealed class ProjectNoSecretsTests
{
    [Fact]
    public void ProjectMessages_DoNotContainSecrets()
    {
        var all = string.Join("\n",
            ProjectMessages.NotLinked, ProjectMessages.RelinkRequired, ProjectMessages.ResetConfirmation,
            ProjectMessages.SelectedConfirmation("X"), ProjectMessages.Title,
            ProjectErrors.ProjectUnavailable.Message, ProjectErrors.ProjectListUnavailable.Message,
            ProjectErrors.ProjectSaveFailed.Message, ProjectErrors.ProjectCallbackInvalid.Message);
        all.Should().NotContain("token").And.NotContain("secret").And.NotContain("AccessToken").And.NotContain("RefreshToken");
    }

    [Fact]
    public void CallbackData_NoSecrets()
    {
        ProjectCallbackData.BuildSelect("p1").Should().NotContain("token").And.NotContain("secret");
        ProjectCallbackData.Reset.Should().NotContain("token");
        ProjectCallbackData.Inbox.Should().NotContain("token");
    }

    [Fact]
    public void ProjectSelection_HasNoSecretFields()
    {
        var sel = new ProjectSelection("p1", "p1", "X", false, true);
        sel.ToString().Should().NotContain("token").And.NotContain("secret").And.NotContain("Protected");
    }
}
