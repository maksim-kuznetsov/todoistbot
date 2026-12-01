namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using TodoistBot.Application.Todoist.Projects;

public sealed class ProjectCallbackDataTests
{
    [Theory]
    [InlineData("td:project:inbox", true)]
    [InlineData("td:project:reset", true)]
    [InlineData("td:project:noop", true)]
    [InlineData("td:project:page:1", true)]
    [InlineData("td:project:select:p1", true)]
    [InlineData("td:tasks:more", false)]
    [InlineData("td:unlink:ok:x", false)]
    [InlineData("", false)]
    public void IsProject_Prefix(string data, bool expected) => ProjectCallbackData.IsProject(data).Should().Be(expected);

    [Fact]
    public void BuildSelect_RoundTrip()
    {
        var data = ProjectCallbackData.BuildSelect("p1");
        data.Should().Be("td:project:select:p1");
        data.Length.Should().BeLessThanOrEqualTo(64);
        ProjectCallbackData.TryParseSelect(data, out var id).Should().BeTrue();
        id.Should().Be("p1");
    }

    [Fact]
    public void TryParseSelect_RejectsInvalid()
    {
        ProjectCallbackData.TryParseSelect("td:project:select:", out _).Should().BeFalse();
        ProjectCallbackData.TryParseSelect("td:project:select:bad id", out _).Should().BeFalse();
        ProjectCallbackData.TryParseSelect("td:project:select:a:b", out _).Should().BeFalse();
        ProjectCallbackData.TryParseSelect("td:project:select:" + new string('a', 41), out _).Should().BeFalse();
        ProjectCallbackData.TryParseSelect("td:tasks:done:x", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("td:project:page:1", 1)]
    [InlineData("td:project:page:3", 3)]
    public void TryParsePage_Valid(string data, int expected)
    {
        ProjectCallbackData.TryParsePage(data, out var page).Should().BeTrue();
        page.Should().Be(expected);
    }

    [Theory]
    [InlineData("td:project:page:0")]
    [InlineData("td:project:page:-1")]
    [InlineData("td:project:page:")]
    [InlineData("td:project:page:x")]
    [InlineData("td:project:select:p1")]
    public void TryParsePage_Invalid(string data) => ProjectCallbackData.TryParsePage(data, out _).Should().BeFalse();

    [Fact]
    public void BuildPage_RejectsLessThanOne() => FluentActions.Invoking(() => ProjectCallbackData.BuildPage(0)).Should().Throw<ArgumentOutOfRangeException>();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a:b")]
    public void IsValidProjectId_Rejects(string? id) => ProjectCallbackData.IsValidProjectId(id).Should().BeFalse();

    [Fact]
    public void CallbackData_ContainsNoSecrets()
    {
        var data = ProjectCallbackData.BuildSelect("p1");
        data.Should().NotContain("token").And.NotContain("secret").And.NotContain("access");
    }
}
