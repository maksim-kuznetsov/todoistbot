namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TaskListTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Tasks_ShowsFirstPageAndMoreLoadsNextPage()
    {
        var user = await SeedUserAsync(9201);
        await SeedBindingAsync(user);
        ConfigureTasks(25);
        ConfigureProjects();

        await RouteMessageAsync(9201, "/tasks");

        var first = Sender.RichMessages.Last(message => message.UserId.Value == 9201);
        first.Text.Should().Contain("Задачи: 25").And.Contain("Показаны 1–20");
        first.ButtonRows.SelectMany(row => row)
            .Should().Contain(button => button.Text == "Показать ещё");

        var more = first.ButtonRows.SelectMany(row => row)
            .Single(button => button.Text == "Показать ещё");
        await RouteCallbackAsync(9201, more.CallbackData, first.MessageId);

        var edit = Sender.RichEdits.Last(message => message.UserId.Value == 9201);
        edit.Text.Should().Contain("Показаны 21–25").And.Contain("Задача 21");
        edit.ButtonRows.SelectMany(row => row)
            .Should().NotContain(button => button.Text == "Показать ещё");
    }

    [IntegrationFact]
    public async Task Tasks_EmptyList_ShowsEmptyState()
    {
        var user = await SeedUserAsync(9202);
        await SeedBindingAsync(user);
        ConfigureTasks(0);
        ConfigureProjects();

        await RouteMessageAsync(9202, "/tasks");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9202 && message.Text.Contains("Активных задач нет"));
        Sender.RichMessages.Should().NotContain(message => message.UserId.Value == 9202);
    }

    [IntegrationFact]
    public async Task Tasks_ShowsProjectDueAndPriority()
    {
        var user = await SeedUserAsync(9203);
        await SeedBindingAsync(user);
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        TaskJson("task-1", "Купить молоко", "inbox", 4, "2026-12-12"),
                        TaskJson("task-2", "Отчёт", "work", 1, null),
                    },
                    ["next_cursor"] = null!,
                }));
        ConfigureProjects();

        await RouteMessageAsync(9203, "/tasks");

        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9203);
        // Фича 005: без выбора показываются только задачи «Входящих»; задачи проекта «Работа» не показаны.
        // Приоритет больше не выводится эмодзи: строка без номера, высокий приоритет — жирным.
        message.Text.Should().Contain("Входящие").And.Contain("Купить молоко").And.Contain("12.12.2026").And.NotContain("Отчёт");
    }

    [IntegrationFact]
    public async Task Tasks_Back_ReturnsToPreviousPage()
    {
        var user = await SeedUserAsync(9205);
        await SeedBindingAsync(user);
        ConfigureTasks(25);
        ConfigureProjects();

        await RouteMessageAsync(9205, "/tasks");

        var first = Sender.RichMessages.Last(message => message.UserId.Value == 9205);
        var more = first.ButtonRows.SelectMany(row => row).Single(button => button.Text == "Показать ещё");
        await RouteCallbackAsync(9205, more.CallbackData, first.MessageId);

        var second = Sender.RichEdits.Last(message => message.UserId.Value == 9205);
        second.Text.Should().Contain("Показаны 21–25");
        var back = second.ButtonRows.SelectMany(row => row).Single(button => button.Text == "‹ Назад");
        await RouteCallbackAsync(9205, back.CallbackData, first.MessageId);

        var backEdit = Sender.RichEdits.Last(message => message.UserId.Value == 9205);
        backEdit.Text.Should().Contain("Показаны 1–20");
        backEdit.ButtonRows.SelectMany(row => row)
            .Should().Contain(button => button.Text == "Показать ещё")
            .And.NotContain(button => button.Text == "‹ Назад");
    }

    [IntegrationFact]
    public async Task Tasks_Refresh_UpdatesSameMessageWithoutNewMessage()
    {
        var user = await SeedUserAsync(9206);
        await SeedBindingAsync(user);
        ConfigureTasks(3);
        ConfigureProjects();

        await RouteMessageAsync(9206, "/tasks");

        var first = Sender.RichMessages.Last(message => message.UserId.Value == 9206);
        first.Text.Should().Contain("Задачи: 3").And.Contain("Задача 01");

        // Список на стороне Todoist изменился (осталась одна задача).
        WireMock.Reset();
        ConfigureTasks(1);
        ConfigureProjects();

        var refresh = first.ButtonRows.SelectMany(row => row).Single(button => button.Text == "🔄 Обновить");
        await RouteCallbackAsync(9206, refresh.CallbackData, first.MessageId);

        var edit = Sender.RichEdits.Last(message => message.UserId.Value == 9206);
        edit.Text.Should().Contain("Задачи: 1").And.Contain("Задача 01");
        Sender.RichMessages.Count(message => message.UserId.Value == 9206).Should().Be(1);
    }

    [IntegrationFact]
    public async Task Tasks_Refresh_WithStaleSnapshot_RebuildsListInPlace()
    {
        var user = await SeedUserAsync(9207);
        await SeedBindingAsync(user);
        ConfigureTasks(3);
        ConfigureProjects();

        await RouteMessageAsync(9207, "/tasks");
        var first = Sender.RichMessages.Last(message => message.UserId.Value == 9207);

        // Снимка для этого сообщения нет (эмуляция «устарел»/рестарта): список должен перестроиться
        // в том же сообщении, без ответа «Список устарел».
        var staleMessageId = first.MessageId + 1000;
        await RouteCallbackAsync(9207, "td:tasks:refresh", staleMessageId);

        Sender.RichEdits.Should().Contain(edit => edit.UserId.Value == 9207 && edit.MessageId == staleMessageId);
        Sender.Answers.Should().Contain(answer => answer.Text == "Список обновлён.");
        Sender.Answers.Should().NotContain(answer => answer.Text.Contains("устарел"));
    }

    private void ConfigureTasks(int count)
    {
        var tasks = Enumerable.Range(1, count)
            .Select(index => TaskJson($"task-{index}", $"Задача {index:D2}", "inbox", 1, null))
            .ToArray();

        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = tasks,
                    ["next_cursor"] = null!,
                }));
    }

    [IntegrationFact]
    public async Task Tasks_NestedTasks_AreShownAsTree()
    {
        var user = await SeedUserAsync(9204);
        await SeedBindingAsync(user);
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        TaskJson("parent", "Родитель", "inbox", 1, null),
                        TaskJson("child", "Подзадача", "inbox", 1, null, parentId: "parent"),
                    },
                    ["next_cursor"] = null!,
                }));
        ConfigureProjects();

        await RouteMessageAsync(9204, "/tasks");

        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9204);
        var lines = message.Text.Split('\n');
        var parentLine = lines.Single(line => line.Contains("Родитель"));
        var childLine = lines.Single(line => line.Contains("Подзадача"));

        parentLine.Should().NotContain("\u00A0");
        childLine.Should().Contain("\u00A0\u00A0");
        message.Text.IndexOf("Подзадача", StringComparison.Ordinal)
            .Should().BeGreaterThan(message.Text.IndexOf("Родитель", StringComparison.Ordinal));
    }

    private void ConfigureProjects()
    {
        WireMock
            .Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object>
                        {
                            ["id"] = "inbox",
                            ["name"] = "Inbox",
                            ["inbox_project"] = true,
                        },
                        new Dictionary<string, object>
                        {
                            ["id"] = "work",
                            ["name"] = "Работа",
                            ["inbox_project"] = false,
                        },
                    },
                    ["next_cursor"] = null!,
                }));
    }

    private static Dictionary<string, object?> TaskJson(
        string id,
        string content,
        string projectId,
        int priority,
        string? dueDate,
        string? parentId = null)
        => new()
        {
            ["id"] = id,
            ["content"] = content,
            ["project_id"] = projectId,
            ["priority"] = priority,
            ["checked"] = false,
            ["is_deleted"] = false,
            ["parent_id"] = parentId,
            ["due"] = dueDate is null
                ? null
                : new Dictionary<string, object?>
                {
                    ["date"] = dueDate,
                    ["timezone"] = null,
                    ["is_recurring"] = false,
                },
        };
}
