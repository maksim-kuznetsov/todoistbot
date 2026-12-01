namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;

/// <summary>Фича 005: чистая фильтрация задач по эффективному проекту (FR-001/FR-003; research R4; contract §3).</summary>
public sealed class TaskProjectFilterTests
{
    private static TodoistProject Inbox => new("inbox", "Inbox", true);
    private static TodoistProject Work => new("work", "Работа", false);
    private static TodoistProject Other => new("other", "Другой", false);

    private static TodoistTask Task(
        string id,
        string? projectId,
        bool checkedValue = false,
        bool isDeleted = false)
        => new(id, "Задача", projectId, 1, null, checkedValue, isDeleted);

    [Fact]
    public void SelectedProject_ShowsOnlyTasksOfThatProject_ByStableId()
    {
        var tasks = new[]
        {
            Task("a", "work"),
            Task("b", "other"),
            Task("c", null),
            Task("d", "inbox"),
        };

        var result = TaskProjectFilter.FilterByProject(tasks, [Inbox, Work, Other], "work", "inbox");

        result.Select(t => t.Id).Should().BeEquivalentTo(["a"]);
    }

    [Fact]
    public void NoSelection_ShowsOnlyInboxTasks_IncludingTasksWithoutProject()
    {
        var tasks = new[]
        {
            Task("a", "inbox"),
            Task("b", null),
            Task("c", ""),
            Task("d", "   "),
            Task("e", "work"),
            Task("f", "unknown"),
        };

        var result = TaskProjectFilter.FilterByProject(tasks, [Inbox, Work], null, "inbox");

        result.Select(t => t.Id).Should().BeEquivalentTo(["a", "b", "c", "d"]);
    }

    [Fact]
    public void ExplicitInboxId_IsEquivalentToNoSelection()
    {
        var tasks = new[] { Task("a", "inbox"), Task("b", null), Task("c", "work") };

        var result = TaskProjectFilter.FilterByProject(tasks, [Inbox, Work], "inbox", "inbox");

        result.Select(t => t.Id).Should().BeEquivalentTo(["a", "b"]);
    }

    [Fact]
    public void UnknownProjectId_Task_IsNotShown_AndNotCountedAsInbox()
    {
        var tasks = new[] { Task("a", "ghost"), Task("b", null) };

        var inbox = TaskProjectFilter.FilterByProject(tasks, [Inbox, Work], null, "inbox");
        var work = TaskProjectFilter.FilterByProject(tasks, [Inbox, Work], "work", "inbox");

        inbox.Select(t => t.Id).Should().BeEquivalentTo(["b"]);
        work.Should().BeEmpty();
    }

    [Fact]
    public void InactiveAndInvalidTasks_AreExcluded()
    {
        var tasks = new[]
        {
            Task("done", "work", checkedValue: true),
            Task("deleted", "work", isDeleted: true),
            Task("", "work"),
            Task("   ", "work"),
            Task("ok", "work"),
        };

        var result = TaskProjectFilter.FilterByProject(tasks, [Work], "work", null);

        result.Select(t => t.Id).Should().BeEquivalentTo(["ok"]);
    }

    [Fact]
    public void DuplicateTaskIds_AreDeduplicated()
    {
        var tasks = new[] { Task("a", "work"), Task("a", "work"), Task("b", "work") };

        var result = TaskProjectFilter.FilterByProject(tasks, [Work], "work", null);

        result.Select(t => t.Id).Should().BeEquivalentTo(["a", "b"]);
    }

    [Fact]
    public void Matching_IsByProjectId_NotByProjectName()
    {
        var tasks = new[] { Task("a", "work") };
        var renamed = new[] { Work with { Name = "Совсем другое имя" } };

        var result = TaskProjectFilter.FilterByProject(tasks, renamed, "work", null);

        result.Select(t => t.Id).Should().BeEquivalentTo(["a"]);
    }

    [Fact]
    public void TaskContent_IsNotModified()
    {
        var task = Task("a", "work");

        var result = TaskProjectFilter.FilterByProject(new[] { task }, [Work], "work", null);

        result.Single().Content.Should().Be("Задача");
    }

    [Fact]
    public void InboxMatching_WhenNoInboxProjectProvided_StillMatchesTasksWithoutProject()
    {
        var tasks = new[] { Task("a", null), Task("b", "work") };

        var result = TaskProjectFilter.FilterByProject(tasks, [], null, null);

        result.Select(t => t.Id).Should().BeEquivalentTo(["a"]);
    }
}
