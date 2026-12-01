namespace TodoistBot.UnitTests.Tasks;

using System.Text;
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

        var items = _renderer.MapAndSort(tasks);

        items.Select(item => item.TaskId)
            .Should().ContainInOrder("earlier", "later", "no-due-1", "no-due-2");
    }

    [Fact]
    public void MapAndSort_OrdersDueAboveUndated_ThenNewestFirst()
    {
        var older = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var newer = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        var tasks = new[]
        {
            TaskTestContext.Task("no-due-old", "Старая", addedAt: older),
            TaskTestContext.Task("due-late", "Позже", due: new TodoistDue("2026-12-20", null, false)),
            TaskTestContext.Task("no-due-new", "Новая", addedAt: newer),
            TaskTestContext.Task("due-soon", "Скоро", due: new TodoistDue("2026-12-05", null, false)),
        };

        var items = _renderer.MapAndSort(tasks);

        items.Select(item => item.TaskId)
            .Should().ContainInOrder("due-soon", "due-late", "no-due-new", "no-due-old");
    }

    [Fact]
    public void MapAndSort_TaskWithoutAddedAt_GoesLastInUndatedGroup()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("unknown", "Без даты"),
            TaskTestContext.Task("dated", "С датой", addedAt: new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)),
        };

        var items = _renderer.MapAndSort(tasks);

        items.Select(item => item.TaskId).Should().ContainInOrder("dated", "unknown");
    }

    [Fact]
    public void MapAndSort_MarksHighPriorityTasksAsBold()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("p4", "Обычная", priority: 1),
            TaskTestContext.Task("p1", "Срочная", priority: 4),
            TaskTestContext.Task("p2", "Высокая", priority: 3),
            TaskTestContext.Task("p3", "Средняя", priority: 2),
        };

        var items = _renderer.MapAndSort(tasks);

        items.Single(item => item.TaskId == "p1").IsBold.Should().BeTrue();
        items.Single(item => item.TaskId == "p2").IsBold.Should().BeTrue();
        items.Single(item => item.TaskId == "p3").IsBold.Should().BeFalse();
        items.Single(item => item.TaskId == "p4").IsBold.Should().BeFalse();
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

        var items = _renderer.MapAndSort(tasks);

        items.Single(item => item.TaskId == "all-day").DueText.Should().Be("12.12.2026");
        items.Single(item => item.TaskId == "floating").DueText.Should().Be("12.12.2026 10:30");
        items.Single(item => item.TaskId == "fixed").DueText.Should().Be("12.12.2026 10:30");
        items.Single(item => item.TaskId == "none").DueText.Should().Be("Без срока");
    }

    [Fact]
    public void Render_FirstPage_ShowsPageSizeItemsAndMoreButton()
    {
        var items = Enumerable.Range(1, 22)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}", prioritySortKey: 4))
            .ToList();
        var rendered = _renderer.Render(View(items));

        var text = Flatten(rendered.Message);
        text.Should().Contain("Задачи: 22").And.Contain("Показаны 1–20").And.Contain("Задача 20");
        text.Should().NotContain("Задача 21");
        Buttons(rendered.Message).Should().Contain(button => button.Label == "Показать ещё");
        Actions(rendered.Message).Should().HaveCount(20);
    }

    [Fact]
    public void Render_LastPage_HasNoMoreButtonAndKeepsOrder()
    {
        var items = Enumerable.Range(1, 22)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}", prioritySortKey: 4))
            .ToList();
        var rendered = _renderer.Render(View(items, pageIndex: 1));

        Flatten(rendered.Message).Should().Contain("Показаны 21–22").And.Contain("Задача 21");
        Buttons(rendered.Message).Should().NotContain(button => button.Label == "Показать ещё");
        Actions(rendered.Message).Should().HaveCount(2);
    }

    [Fact]
    public void Render_CompletedItem_HasReopenAction()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("task-1", "Первая", isCompleted: true),
            TaskTestContext.Item("task-2", "Вторая"),
        };

        var rendered = _renderer.Render(View(items));

        Flatten(rendered.Message).Should().Contain("Первая");
        var actions = Actions(rendered.Message);
        actions.Should().Contain(action => action.CallbackData == TaskCallbackData.BuildReopen("task-1"));
        actions.Should().NotContain(action => action.CallbackData == TaskCallbackData.BuildDone("task-1"));
    }

    [Fact]
    public void Render_HighPriorityTitle_IsBold()
    {
        var items = new List<TaskListItem> { TaskTestContext.Item("task-1", "Купить молоко", prioritySortKey: 1) };

        var rendered = _renderer.Render(View(items));

        BoldTexts(rendered.Message).Should().Contain(text => text.Contains("Купить молоко"));
    }

    [Fact]
    public void Render_RegularPriorityTitle_IsNotBold()
    {
        var items = new List<TaskListItem> { TaskTestContext.Item("task-1", "Купить молоко", prioritySortKey: 4) };

        var rendered = _renderer.Render(View(items));

        BoldTexts(rendered.Message).Should().BeEmpty();
        Flatten(rendered.Message).Should().Contain("Купить молоко");
    }

    [Fact]
    public void Render_RowDoesNotContainProjectName()
    {
        var view = new TaskListView(
            1,
            "acc",
            5,
            0,
            DateTimeOffset.UtcNow,
            new[] { TaskTestContext.Item("1", "A") },
            "work",
            "Работа",
            false);

        var text = Flatten(_renderer.Render(view).Message);

        text.Should().Contain("Проект «Работа».");
        text.Should().Contain("A · Без срока");
        // Проект встречается только в заголовке, в строке задачи его нет.
        text.Split("Работа").Length.Should().Be(2);
    }

    [Fact]
    public void Render_LongTitle_IsTruncated()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("task-1", new string('а', 300)),
        };
        var rendered = _renderer.Render(View(items));

        Flatten(rendered.Message).Should().Contain("…");
    }

    [Fact]
    public void Render_EmptyTitle_UsesFallback()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("task-1", "   "),
        };

        Flatten(_renderer.Render(View(items)).Message).Should().Contain("(без названия)");
    }

    [Fact]
    public void Render_CallbackData_DoesNotExceedTelegramLimit()
    {
        var items = Enumerable.Range(1, 10)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}"))
            .ToList();

        var rendered = _renderer.Render(View(items));

        Actions(rendered.Message).Should().OnlyContain(action => action.CallbackData.Length <= 64);
    }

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

        var text = Flatten(_renderer.Render(view).Message);

        text.Should().StartWith("Проект «Работа».");
        text.Should().Contain("Задачи: 2").And.Contain("Показаны 1–2");
    }

    [Fact]
    public void Render_InboxProject_Header()
    {
        var view = new TaskListView(1, "acc", 5, 0, DateTimeOffset.UtcNow, new[] { TaskTestContext.Item("1", "A") }, "inbox", "Входящие", true);

        Flatten(_renderer.Render(view).Message).Should().Contain("Проект «Входящие».");
    }

    // ===== Фича 008: дерево вложенных задач и отступ =====

    [Fact]
    public void MapAndSort_PlacesSubtasksUnderParentWithGreaterDepth()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("parent", "Родитель"),
            TaskTestContext.Task("child-a", "Дочерняя A", parentId: "parent"),
            TaskTestContext.Task("child-b", "Дочерняя B", parentId: "parent"),
            TaskTestContext.Task("root-2", "Второй корень"),
        };

        var items = _renderer.MapAndSort(tasks);

        items.Single(item => item.TaskId == "parent").Depth.Should().Be(0);
        items.Single(item => item.TaskId == "root-2").Depth.Should().Be(0);
        items.Single(item => item.TaskId == "child-a").Depth.Should().Be(1);
        items.Single(item => item.TaskId == "child-b").Depth.Should().Be(1);
        items.Select(item => item.TaskId).Should().ContainInOrder("parent", "child-a", "child-b");
    }

    [Fact]
    public void MapAndSort_SupportsMultipleNestingLevels()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("grand", "Дедушка"),
            TaskTestContext.Task("parent", "Родитель", parentId: "grand"),
            TaskTestContext.Task("child", "Ребёнок", parentId: "parent"),
        };

        var items = _renderer.MapAndSort(tasks);

        items.Single(item => item.TaskId == "grand").Depth.Should().Be(0);
        items.Single(item => item.TaskId == "parent").Depth.Should().Be(1);
        items.Single(item => item.TaskId == "child").Depth.Should().Be(2);
        items.Select(item => item.TaskId).Should().ContainInOrder("grand", "parent", "child");
    }

    [Fact]
    public void MapAndSort_TaskWithMissingParent_BecomesRoot()
    {
        var items = _renderer.MapAndSort([TaskTestContext.Task("child", "Сирота", parentId: "missing")]);

        items.Should().ContainSingle();
        items[0].Depth.Should().Be(0);
    }

    [Fact]
    public void MapAndSort_CycleAndSelfParent_DoNotHangOrLoseTasks()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("a", "A", parentId: "b"),
            TaskTestContext.Task("b", "B", parentId: "a"),
            TaskTestContext.Task("c", "C", parentId: "c"),
        };

        var items = _renderer.MapAndSort(tasks);

        items.Select(item => item.TaskId).Should().BeEquivalentTo(new[] { "a", "b", "c" });
        items.Should().OnlyContain(item => item.Depth >= 0);
    }

    [Fact]
    public void MapAndSort_OrdersSiblingsByExistingRules()
    {
        var tasks = new[]
        {
            TaskTestContext.Task("parent", "Родитель"),
            TaskTestContext.Task("child-late", "Позже", parentId: "parent", due: new TodoistDue("2026-12-13", null, false)),
            TaskTestContext.Task("child-soon", "Раньше", parentId: "parent", due: new TodoistDue("2026-12-05", null, false)),
        };

        var items = _renderer.MapAndSort(tasks);

        items.Select(item => item.TaskId).Should().ContainInOrder("parent", "child-soon", "child-late");
    }

    [Fact]
    public void Render_IndentsSubtasksAndNotRoots()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("root", "Корень"),
            TaskTestContext.Item("child", "Ребёнок", depth: 1),
        };

        var rendered = _renderer.Render(View(items));
        var lines = Flatten(rendered.Message).Split('\n');

        lines.Single(line => line.Contains("Ребёнок")).Should().StartWith("\u00A0\u00A0");
        lines.Single(line => line.Contains("Корень")).Should().NotContain("\u00A0");
        rendered.Fallback.Text.Should().Contain("\u00A0\u00A0⬜ Ребёнок");
    }

    [Fact]
    public void Render_DeepDepth_IndentIsCappedButTaskKept()
    {
        var renderer = new TaskListRenderer(Options.Create(new TaskManagementOptions { MaxIndentDepth = 3, TreeIndentSize = 2 }));
        var items = new List<TaskListItem> { TaskTestContext.Item("deep", "Глубоко", depth: 10) };

        var text = Flatten(renderer.Render(View(items)).Message);

        text.Should().Contain("Глубоко");
        text.Should().Contain(new string('\u00A0', 6)); // min(10, 3) * 2
        text.Should().NotContain(new string('\u00A0', 8));
    }

    [Fact]
    public void Render_LongNestedTitle_TruncatesAndKeepsIndent()
    {
        var items = new List<TaskListItem>
        {
            TaskTestContext.Item("deep", new string('а', 300), depth: 2),
        };

        var text = Flatten(_renderer.Render(View(items)).Message);

        text.Should().Contain("…");
        text.Should().Contain(new string('\u00A0', 4)); // depth 2 * TreeIndentSize 2
    }

    // ===== Фича 009: приглушённый срок =====

    [Fact]
    public void Render_DueIsMuted_TitleIsSeparate()
    {
        var items = new List<TaskListItem> { TaskTestContext.Item("task-1", "Купить молоко", prioritySortKey: 1) };

        var rendered = _renderer.Render(View(items));

        MutedTexts(rendered.Message).Should().ContainSingle().Which.Should().Be("Без срока");
        BoldTexts(rendered.Message).Should().ContainSingle().Which.Should().Be("Купить молоко");
        Flatten(rendered.Message).Should().Contain("Купить молоко · Без срока");
    }

    [Fact]
    public void Render_RegularPriority_DueStillMuted()
    {
        var items = new List<TaskListItem> { TaskTestContext.Item("task-1", "Обычная", prioritySortKey: 4) };

        var rendered = _renderer.Render(View(items));

        BoldTexts(rendered.Message).Should().BeEmpty();
        MutedTexts(rendered.Message).Should().ContainSingle().Which.Should().Be("Без срока");
    }

    // ===== Фича 009: навигация назад/вперёд =====

    [Fact]
    public void Render_FirstPage_HasMoreAndRefresh_NoBack()
    {
        var items = PageItems(45);
        var rendered = _renderer.Render(View(items, pageIndex: 0));

        var buttons = Buttons(rendered.Message);
        buttons.Should().Contain(button => button.Label == "Показать ещё" && button.CallbackData == "td:tasks:page:1");
        buttons.Should().Contain(button => button.Label == "🔄 Обновить" && button.CallbackData == "td:tasks:refresh");
        buttons.Should().NotContain(button => button.Label == "‹ Назад");
    }

    [Fact]
    public void Render_MiddlePage_HasBackAndMoreAndRefresh()
    {
        var items = PageItems(45);
        var rendered = _renderer.Render(View(items, pageIndex: 1));

        var buttons = Buttons(rendered.Message);
        buttons.Should().Contain(button => button.Label == "‹ Назад" && button.CallbackData == "td:tasks:page:0");
        buttons.Should().Contain(button => button.Label == "Показать ещё" && button.CallbackData == "td:tasks:page:2");
        buttons.Should().Contain(button => button.Label == "🔄 Обновить");
    }

    [Fact]
    public void Render_LastPage_HasBackAndRefresh_NoMore()
    {
        var items = PageItems(45);
        var rendered = _renderer.Render(View(items, pageIndex: 2));

        var buttons = Buttons(rendered.Message);
        buttons.Should().Contain(button => button.Label == "‹ Назад" && button.CallbackData == "td:tasks:page:1");
        buttons.Should().NotContain(button => button.Label == "Показать ещё");
        buttons.Should().Contain(button => button.Label == "🔄 Обновить");
    }

    [Fact]
    public void Render_SinglePage_HasRefreshAndAdd()
    {
        var items = PageItems(5);
        var rendered = _renderer.Render(View(items));

        var buttons = Buttons(rendered.Message);
        buttons.Select(button => button.Label).Should().ContainInOrder("🔄 Обновить", "➕ Добавить");
    }

    [Fact]
    public void Render_PageIndexBeyondRange_IsClampedToLastPage()
    {
        var items = PageItems(45);
        var rendered = _renderer.Render(View(items, pageIndex: 99));

        Flatten(rendered.Message).Should().Contain("Показаны 41–45");
    }

    // ===== Фича 009: fallback и уведомление =====

    [Fact]
    public void Render_Fallback_ContainsNavigationAndRefresh()
    {
        var items = PageItems(45);
        var rendered = _renderer.Render(View(items, pageIndex: 1));

        var fallbackButtons = rendered.Fallback.ButtonRows.SelectMany(row => row).ToList();
        fallbackButtons.Should().Contain(button => button.Text == "‹ Назад" && button.CallbackData == "td:tasks:page:0");
        fallbackButtons.Should().Contain(button => button.Text == "Показать ещё" && button.CallbackData == "td:tasks:page:2");
        fallbackButtons.Should().Contain(button => button.Text == "🔄 Обновить" && button.CallbackData == "td:tasks:refresh");
        rendered.Fallback.Text.Should().Contain("Задача 21");
    }

    [Fact]
    public void RenderNotice_ShowsTextWithAddAndRefreshButtons()
    {
        var rendered = _renderer.RenderNotice("Активных задач нет в «Входящие».");

        Flatten(rendered.Message).Should().Contain("Активных задач нет");
        rendered.Message.ButtonRows.Should().HaveCount(1);
        rendered.Message.ButtonRows[0].Buttons.Select(button => button.Label)
            .Should().ContainInOrder("🔄 Обновить", "➕ Добавить");
        rendered.Fallback.Text.Should().Contain("Активных задач нет");
        rendered.Fallback.ButtonRows.Should().HaveCount(1);
    }

    // ===== Фича 010: элементы управления в одном ряду =====

    [Fact]
    public void Render_ControlButtons_AreOnSingleRow_FirstPage()
    {
        var rendered = _renderer.Render(View(PageItems(45), pageIndex: 0));

        rendered.Message.ButtonRows.Should().HaveCount(1);
        rendered.Message.ButtonRows[0].Buttons.Select(button => button.Label)
            .Should().ContainInOrder("Показать ещё", "🔄 Обновить", "➕ Добавить");
    }

    [Fact]
    public void Render_ControlButtons_AreOnSingleRow_MiddlePage()
    {
        var rendered = _renderer.Render(View(PageItems(45), pageIndex: 1));

        rendered.Message.ButtonRows.Should().HaveCount(1);
        rendered.Message.ButtonRows[0].Buttons.Select(button => button.Label)
            .Should().ContainInOrder("‹ Назад", "Показать ещё", "🔄 Обновить", "➕ Добавить");
    }

    [Fact]
    public void Render_ControlButtons_AreOnSingleRow_LastPage()
    {
        var rendered = _renderer.Render(View(PageItems(45), pageIndex: 2));

        rendered.Message.ButtonRows.Should().HaveCount(1);
        rendered.Message.ButtonRows[0].Buttons.Select(button => button.Label)
            .Should().ContainInOrder("‹ Назад", "🔄 Обновить", "➕ Добавить");
    }

    [Fact]
    public void Render_ControlButtons_AreOnSingleRow_SinglePage()
    {
        var rendered = _renderer.Render(View(PageItems(5)));

        rendered.Message.ButtonRows.Should().HaveCount(1);
        rendered.Message.ButtonRows[0].Buttons.Select(button => button.Label)
            .Should().ContainInOrder("🔄 Обновить", "➕ Добавить");
    }

    [Fact]
    public void Render_AddButton_HasAddCallback()
    {
        var rendered = _renderer.Render(View(PageItems(5)));

        Buttons(rendered.Message).Should().Contain(button =>
            button.Label == "➕ Добавить" && button.CallbackData == TaskCallbackData.Add);
    }

    [Fact]
    public void Render_Fallback_ControlButtons_AreOnSingleRow()
    {
        var rendered = _renderer.Render(View(PageItems(45), pageIndex: 1));

        var lastRow = rendered.Fallback.ButtonRows[^1];
        lastRow.Select(button => button.Text)
            .Should().ContainInOrder("‹ Назад", "Показать ещё", "🔄 Обновить", "➕ Добавить");
    }

    private static List<TaskListItem> PageItems(int count)
        => Enumerable.Range(1, count)
            .Select(index => TaskTestContext.Item($"task-{index}", $"Задача {index}", prioritySortKey: 4))
            .ToList();

    private static IReadOnlyList<string> MutedTexts(TelegramRichMessage message)
        => message.Paragraphs
            .SelectMany(paragraph => paragraph.Inlines)
            .OfType<TelegramRichMuted>()
            .Select(muted => muted.Text)
            .ToList();

    private static string Flatten(TelegramRichMessage message)
    {
        var builder = new StringBuilder();
        foreach (var paragraph in message.Paragraphs)
        {
            foreach (var inline in paragraph.Inlines)
            {
                switch (inline)
                {
                    case TelegramRichText text:
                        builder.Append(text.Text);
                        break;
                    case TelegramRichBold bold:
                        builder.Append(bold.Text);
                        break;
                    case TelegramRichMuted muted:
                        builder.Append(muted.Text);
                        break;
                }
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }

    private static IReadOnlyList<string> BoldTexts(TelegramRichMessage message)
        => message.Paragraphs
            .SelectMany(paragraph => paragraph.Inlines)
            .OfType<TelegramRichBold>()
            .Select(bold => bold.Text)
            .ToList();

    private static IReadOnlyList<TelegramRichAction> Actions(TelegramRichMessage message)
        => message.Paragraphs.SelectMany(paragraph => paragraph.Inlines).OfType<TelegramRichAction>().ToList();

    private static IReadOnlyList<TelegramRichButton> Buttons(TelegramRichMessage message)
        => message.ButtonRows.SelectMany(row => row.Buttons).ToList();

    private static TaskListView View(IReadOnlyList<TaskListItem> items, int pageIndex = 0)
        => new(
            TaskTestContext.TelegramUserIdValue,
            "todoist-account",
            TaskTestContext.MessageId,
            pageIndex,
            DateTimeOffset.UtcNow,
            items);
}
