namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;

public sealed class TaskListRendererTests
{
    private readonly TaskListRenderer _renderer = new(Options.Create(new TaskManagementOptions()));

    [Fact]
    public void MapAndSort_SortsByDueThenPriorityThenTitle()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("no-due-2", "Без срока Б", priority: 1),
            TaskTestContext.Task("later", "Позже", priority: 4, due: new TodoistDue("2026-12-13", null, false)),
            TaskTestContext.Task("no-due-1", "Без срока А", priority: 4),
            TaskTestContext.Task("earlier", "Раньше", priority: 1, due: new TodoistDue("2026-12-12", null, false)),
        };

        var items = _renderer.MapAndSort(tasks, new Dictionary<string, string>());

        items.Select(item => item.TaskId)
            .Should().ContainInOrder("earlier", "later", "no-due-1", "no-due-2");
    }

    [Fact]
    public void MapAndSort_MapsPriorityToP1P4AndProjectFallback()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("p4", "Обычная", priority: 1, projectId: "inbox"),
            TaskTestContext.Task("p1", "Срочная", priority: 4, projectId: "work"),
            TaskTestContext.Task("none", "Без проекта", priority: 2),
        };

        var items = _renderer.MapAndSort(
            tasks,
            new Dictionary<string, string>
            {
                ["inbox"] = "Входящие",
                ["work"] = "Работа",
            });

        items.Single(item => item.TaskId == "p1").PriorityLabel.Should().Be("P1");
        items.Single(item => item.TaskId == "p4").PriorityLabel.Should().Be("P4");
        items.Single(item => item.TaskId == "p1").ProjectName.Should().Be("Работа");
        items.Single(item => item.TaskId == "p4").ProjectName.Should().Be("Входящие");
        items.Single(item => item.TaskId == "none").ProjectName.Should().Be("Входящие");
    }

    [Fact]
    public void MapAndSort_FormatsDueDates()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("all-day", "День", due: new TodoistDue("2026-12-12", null, false)),
            TaskTestContext.Task("floating", "Плавающая", due: new TodoistDue("2026-12-12T10:30:00", null, false)),
            TaskTestContext.Task("fixed", "Фиксированная", due: new TodoistDue("2026-12-12T10:30:00Z", "UTC", false)),
            TaskTestContext.Task("none", "Без срока"),
        };

        var items = _renderer.MapAndSort(tasks, new Dictionary<string, string>());

        items.Single(item => item.TaskId == "all-day").DueText.Should().Be("12.12.2026");
        items.Single(item => item.TaskId == "floating").DueText.Should().Be("12.12.2026 10:30");
        items.Single(item => item.TaskId == "fixed").DueText.Should().Be("12.12.2026 10:30");
        items.Single(item => item.TaskId == "none").DueText.Should().Be("Без срока");
    }

    [Fact]
    public void Render_FirstPage_ShowsTenItemsAndMoreButton()
    {
        var items = Enumerable.Range(1, 12)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}", prioritySortKey: 4))
            .ToList();
        var rendered = _renderer.Render(View(items));

        rendered.Text.Should().Contain("Задачи: 12").And.Contain("Показаны 1–10").And.Contain("10. Задача 10");
        rendered.Text.Should().NotContain("11. Задача 11");
        rendered.ButtonRows.SelectMany(row => row).Should().Contain(button => button.Text == "Показать ещё");
        rendered.ButtonRows.SelectMany(row => row).Count(button => button.Text.StartsWith("Выполнить")).Should().Be(10);
    }

    [Fact]
    public void Render_LastPage_HasNoMoreButtonAndUsesGlobalNumbers()
    {
        var items = Enumerable.Range(1, 12)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}", prioritySortKey: 4))
            .ToList();
        var rendered = _renderer.Render(View(items, pageIndex: 1));

        rendered.Text.Should().Contain("Показаны 11–12").And.Contain("11. Задача 11");
        rendered.ButtonRows.SelectMany(row => row).Should().NotContain(button => button.Text == "Показать ещё");
        rendered.ButtonRows.SelectMany(row => row).Select(button => button.Text)
            .Should().ContainInOrder("Выполнить 11", "Выполнить 12");
    }

    [Fact]
    public void Render_CompletedItem_HasCheckmarkAndNoButton()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("task-1", "Первая", isCompleted: true),
            TaskTestContext.Item("task-2", "Вторая"),
        };

        var rendered = _renderer.Render(View(items));

        rendered.Text.Should().Contain("✅ 1. Первая");
        rendered.ButtonRows.SelectMany(row => row).Should().OnlyContain(button => !button.CallbackData.Contains("task-1"));
    }

    [Fact]
    public void Render_LongTitleAndProject_AreTruncated()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("task-1", new string('а', 300)),
        };
        var rendered = _renderer.Render(View(items));

        rendered.Text.Should().Contain("…");
        rendered.Text.Length.Should().BeLessThanOrEqualTo(4096);
    }

    [Fact]
    public void Render_EmptyTitle_UsesFallback()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("task-1", "   "),
        };

        _renderer.Render(View(items)).Text.Should().Contain("(без названия)");
    }

    [Fact]
    public void Render_CallbackData_DoesNotExceedTelegramLimit()
    {
        var items = Enumerable.Range(1, 10)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}"))
            .ToList();

        var rendered = _renderer.Render(View(items));

        rendered.ButtonRows.SelectMany(row => row)
            .Should().OnlyContain(button => button.CallbackData.Length <= 64);
    }

    private static TaskListView View(IReadOnlyList<TaskListItem> items, int pageIndex = 0)
        => new(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            pageIndex,
            DateTimeOffset.UtcNow,
            items);

    // Фича 005: заголовок показывает проект; счётчики по отфильтрованному набору.
    [Fact]
    public void Render_ShowsProjectHeader_AndCountsFilteredSet()
    {
        var items = new[]
        {
            TaskTestContext.Item("1", "A"),
            TaskTestContext.Item("2", "B"),
        };
        var view = new TaskListView(1, "acc", 5, 0, DateTimeOffset.UtcNow, items, "work", "Работа", false);

        var rendered = _renderer.Render(view);

        rendered.Text.Should().StartWith("Проект «Работа».");
        rendered.Text.Should().Contain("Задачи: 2").And.Contain("Показаны 1–2");
    }

    [Fact]
    public void Render_InboxProject_Header()
    {
        var view = new TaskListView(1, "acc", 5, 0, DateTimeOffset.UtcNow, new[] { TaskTestContext.Item("1", "A") }, "inbox", "Входящие", true);

        var rendered = _renderer.Render(view);

        rendered.Text.Should().Contain("Проект «Входящие».");
    }
}