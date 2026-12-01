namespace TodoistBot.IntegrationTests.Projects;

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

/// <summary>WireMock Todoist `GET /projects` + `POST /tasks` + `project_id`. Principle V/VII. Skipped без Docker.</summary>
public sealed class TaskCreateInProjectTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Add_WithSelectedProject_SendsProjectId_NotInbox()
    {
        var user = await SeedUserAsync(9301);
        await SeedBindingAsync(user);

        await using (var db = CreateDbContext())
        {
            var u = await db.Users.FirstAsync(x => x.TelegramUserId == user.TelegramUserId);
            u.SelectedProjectId = "p1"; // data-model.md User.SelectedProjectId
            await db.SaveChangesAsync();
        }

        WireMock.Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new object[]
                {
                    new Dictionary<string, object> { ["id"] = "inbox", ["name"] = "Inbox", ["inbox_project"] = true },
                    new Dictionary<string, object> { ["id"] = "p1", ["name"] = "Работа", ["inbox_project"] = false },
                },
                ["next_cursor"] = null!,
            }));
        WireMock.Given(Request.Create().WithPath("/api/v1/tasks").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["id"] = "task-1", ["content"] = "купить молоко", ["project_id"] = "p1", ["priority"] = 1, ["checked"] = false,
            }));

        await RouteMessageAsync(9301, "/add купить молоко");

        var post = WireMock.LogEntries.Where(e => e.RequestMessage?.Path == "/api/v1/tasks").Single();
        using var doc = JsonDocument.Parse(post.RequestMessage?.Body ?? "{}");
        doc.RootElement.GetProperty("project_id").GetString().Should().Be("p1");
        doc.RootElement.GetProperty("content").GetString().Should().Be("купить молоко");
        WireMock.LogEntries.Count(e => e.RequestMessage?.Path == "/api/v1/tasks").Should().Be(1); // no POST retry

        Sender.Messages.Should().Contain(m => m.UserId.Value == 9301 && m.Text.Contains("Работа"));
    }

    [IntegrationFact]
    public async Task Add_NoSelection_DoesNotSendProjectId()
    {
        var user = await SeedUserAsync(9302);
        await SeedBindingAsync(user);
        WireMock.Given(Request.Create().WithPath("/api/v1/tasks").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["id"] = "task-1", ["content"] = "x", ["project_id"] = "inbox", ["priority"] = 1, ["checked"] = false,
            }));

        await RouteMessageAsync(9302, "/add x");

        var post = WireMock.LogEntries.Where(e => e.RequestMessage?.Path == "/api/v1/tasks").Single();
        (post.RequestMessage?.Body ?? string.Empty).Should().NotContain("project_id");
    }

    [IntegrationFact]
    public async Task Add_UnavailableSelectedProject_NoPost_NoSilentInbox()
    {
        var user = await SeedUserAsync(9303);
        await SeedBindingAsync(user);
        await using (var db = CreateDbContext())
        {
            var u = await db.Users.FirstAsync(x => x.TelegramUserId == user.TelegramUserId);
            u.SelectedProjectId = "gone";
            await db.SaveChangesAsync();
        }

        WireMock.Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new object[] { new Dictionary<string, object> { ["id"] = "inbox", ["name"] = "Inbox", ["inbox_project"] = true } },
                ["next_cursor"] = null!,
            }));

        await RouteMessageAsync(9303, "/add x");

        WireMock.LogEntries.Count(e => e.RequestMessage?.Path == "/api/v1/tasks").Should().Be(0);
        Sender.Messages.Should().Contain(m => m.UserId.Value == 9303 && m.Text.Contains("недоступен"));
    }
}
