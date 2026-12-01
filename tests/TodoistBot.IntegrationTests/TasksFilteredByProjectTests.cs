namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

/// <summary>Фича 005: `/tasks` фильтруется по эффективному проекту (интеграция, требует Docker + RUN_INTEGRATION_TESTS=1).</summary>
public sealed class TasksFilteredByProjectTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Tasks_SelectedProject_ShowsOnlyThatProject_AndProjectUnavailable()
    {
        var user = await SeedUserAsync(9301);
        await SeedBindingAsync(user);

        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new[]
                {
                    TaskJson("a", "Рабочая", "work", 1),
                    TaskJson("b", "Домашняя", "inbox", 1),
                    TaskJson("c", "Чужая", "other", 1),
                },
                ["next_cursor"] = null!,
            }));

        WireMock
            .Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new object[]
                {
                    new Dictionary<string, object> { ["id"] = "inbox", ["name"] = "Inbox", ["inbox_project"] = true },
                    new Dictionary<string, object> { ["id"] = "work", ["name"] = "Работа", ["inbox_project"] = false },
                    new Dictionary<string, object> { ["id"] = "other", ["name"] = "Другой", ["inbox_project"] = false },
                },
                ["next_cursor"] = null!,
            }));

        // выбран проект work
        user.SelectedProjectId = "work";
        await using (var db = CreateDbContext())
        {
            db.Users.Update(user);
            await db.SaveChangesAsync();
        }

        await RouteMessageAsync(9301, "/tasks");
        var selected = Sender.KeyboardMessages.Last(m => m.UserId.Value == 9301);
        selected.Text.Should().Contain("Работа").And.Contain("Рабочая").And.NotContain("Домашняя").And.NotContain("Чужая");

        // выбранный проект удалён из Todoist (work пропадает) → ProjectUnavailable, no silent-fallback, выбор не сброшен
        WireMock.Reset();
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object> { ["results"] = Array.Empty<object>(), ["next_cursor"] = null! }));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new[] { new Dictionary<string, object> { ["id"] = "inbox", ["name"] = "Inbox", ["inbox_project"] = true } },
                ["next_cursor"] = null!,
            }));

        await RouteMessageAsync(9301, "/tasks");
        Sender.Messages.Should().Contain(m => m.UserId.Value == 9301 && m.Text.Contains("Выбранный проект недоступен"));
    }

    [IntegrationFact]
    public async Task Tasks_NoSelection_ShowsOnlyInbox()
    {
        var user = await SeedUserAsync(9302);
        await SeedBindingAsync(user);

        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new[] { TaskJson("a", "Вход", "inbox", 1), TaskJson("b", "Работа", "work", 1) },
                ["next_cursor"] = null!,
            }));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new object[]
                {
                    new Dictionary<string, object> { ["id"] = "inbox", ["name"] = "Inbox", ["inbox_project"] = true },
                    new Dictionary<string, object> { ["id"] = "work", ["name"] = "Работа", ["inbox_project"] = false },
                },
                ["next_cursor"] = null!,
            }));

        await RouteMessageAsync(9302, "/tasks");

        var message = Sender.KeyboardMessages.Last(m => m.UserId.Value == 9302);
        message.Text.Should().Contain("Вход").And.NotContain("Работа");
    }

    private static Dictionary<string, object?> TaskJson(string id, string content, string projectId, int priority)
        => new()
        {
            ["id"] = id,
            ["content"] = content,
            ["project_id"] = projectId,
            ["priority"] = priority,
            ["checked"] = false,
            ["is_deleted"] = false,
            ["due"] = null,
        };
}
