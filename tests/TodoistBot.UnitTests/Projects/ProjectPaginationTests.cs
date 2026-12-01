namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Projects;

public sealed class ProjectPaginationTests
{
    [Fact]
    public void Render_InboxFirst_PageSize8_TotalPages()
    {
        var projects = new List<TodoistProject> { new("inbox", "Inbox", true) };
        for (var i = 1; i <= 20; i++) projects.Add(new TodoistProject("p" + i, "Проект " + i, false));

        var page1 = ProjectListRenderer.Render(projects, null, 1, true);
        var page2 = ProjectListRenderer.Render(projects, null, 2, true);

        page1.Text.Should().Contain("Страница 1/3").And.Contain("Входящие");
        page2.Text.Should().Contain("Страница 2/3");
        // «Входящие» только на первой странице
        page1.ButtonRows.SelectMany(r => r).Should().Contain(b => b.CallbackData == ProjectCallbackData.Inbox);
    }

    [Fact]
    public void Render_Navigation_PreservesSelection_AndNoop()
    {
        var projects = Enumerable.Range(1, 20).Select(i => new TodoistProject("p" + i, "P" + i, false)).ToList();
        projects.Insert(0, new TodoistProject("inbox", "Inbox", true));

        var view = ProjectListRenderer.Render(projects, "p1", 2, true);

        var flat = view.ButtonRows.SelectMany(r => r);
        flat.Should().Contain(b => b.CallbackData == ProjectCallbackData.BuildPage(1));
        flat.Should().Contain(b => b.CallbackData == ProjectCallbackData.Noop);
        flat.Should().Contain(b => b.CallbackData == ProjectCallbackData.BuildPage(3));
        // выбранный не теряется
        view.Text.Should().Contain("P1");
    }

    [Fact]
    public void Render_UnavailableCurrent_ShowsMessage_NotSilentInbox()
    {
        var view = ProjectListRenderer.Render(new List<TodoistProject> { new("inbox", "Inbox", true) }, "gone", 1, currentValid: false);
        view.Text.Should().Contain("недоступен");
    }

    [Fact]
    public void Render_LongName_Truncated_CallbackById()
    {
        var longName = new string('а', 200);
        var view = ProjectListRenderer.Render(new List<TodoistProject> { new("inbox", "Inbox", true), new("p1", longName, false) }, null, 1, true);
        var button = view.ButtonRows.SelectMany(r => r).Single(b => b.CallbackData == ProjectCallbackData.BuildSelect("p1"));
        button.Text.Length.Should().BeLessThan(longName.Length);
    }

    [Fact]
    public void Render_ResetButton_OnlyWhenNonInboxSelected()
    {
        var projects = new List<TodoistProject> { new("inbox", "Inbox", true), new("p1", "X", false) };
        ProjectListRenderer.Render(projects, null, 1, true).ButtonRows.SelectMany(r => r).Should().NotContain(b => b.CallbackData == ProjectCallbackData.Reset);
        ProjectListRenderer.Render(projects, "p1", 1, true).ButtonRows.SelectMany(r => r).Should().Contain(b => b.CallbackData == ProjectCallbackData.Reset);
    }
}
