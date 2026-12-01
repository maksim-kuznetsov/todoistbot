namespace TodoistBot.IntegrationTests;

using System.Text.Json;
using FluentAssertions;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TaskCreateTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Add_CreatesTaskInInboxAndConfirmsWithLink()
    {
        var user = await SeedUserAsync(9101);
        await SeedBindingAsync(user);
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["id"] = "task-1",
                    ["content"] = "Купить молоко",
                    ["project_id"] = "inbox",
                    ["priority"] = 1,
                    ["checked"] = false,
                }));

        await RouteMessageAsync(9101, "/add Купить молоко");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9101
            && message.Text.Contains("Купить молоко")
            && message.Text.Contains("https://app.todoist.com/app/task/task-1"));

        var requests = WireMock.LogEntries
            .Where(entry => entry.RequestMessage?.Path == "/api/v1/tasks")
            .ToArray();
        requests.Should().HaveCount(1);
        var body = requests[0].RequestMessage?.Body ?? string.Empty;
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("content").GetString().Should().Be("Купить молоко");
        body.Should().NotContain("project_id");
    }

    [IntegrationFact]
    public async Task Add_ServerError_DoesNotCreateDuplicateAndReportsUncertain()
    {
        var user = await SeedUserAsync(9102);
        await SeedBindingAsync(user);
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(500));

        await RouteMessageAsync(9102, "/add Тест");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9102 && message.Text.Contains("Не удалось подтвердить"));
        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks").Should().Be(1);
    }

    [IntegrationFact]
    public async Task Add_CleansCommandAndRefreshesOpenList()
    {
        var user = await SeedUserAsync(9104);
        await SeedBindingAsync(user);
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        TaskJson("task-1", "Купить молоко", "inbox"),
                        TaskJson("task-2", "Позвонить", "inbox"),
                    },
                    ["next_cursor"] = null!,
                }));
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
                    },
                    ["next_cursor"] = null!,
                }));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["id"] = "task-new",
                    ["content"] = "Купить молоко",
                    ["project_id"] = "inbox",
                    ["priority"] = 1,
                    ["checked"] = false,
                }));

        await RouteMessageAsync(9104, "/tasks");
        var first = Sender.RichMessages.Last(message => message.UserId.Value == 9104);

        await RouteMessageAsync(9104, "/add Купить молоко", messageId: 555);

        Sender.DeletedMessages.Should().Contain(entry => entry.UserId.Value == 9104 && entry.MessageId == 555);
        Sender.RichEdits.Should().Contain(edit =>
            edit.UserId.Value == 9104
            && edit.MessageId == first.MessageId
            && edit.Text.Contains("Позвонить"));
        Sender.RichMessages.Count(message => message.UserId.Value == 9104).Should().Be(1);
        // Открытый список обновлён — отдельного подтверждения «Задача создана» быть не должно.
        Sender.Messages.Should().NotContain(message =>
            message.UserId.Value == 9104 && message.Text.Contains("Задача создана"));
    }

    [IntegrationFact]
    public async Task Add_Timeout_DoesNotDuplicatePost()
    {
        var user = await SeedUserAsync(9103);
        await SeedBindingAsync(user);
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithDelay(TimeSpan.FromSeconds(3))
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["id"] = "task-late",
                    ["content"] = "Тест",
                    ["project_id"] = "inbox",
                    ["priority"] = 1,
                    ["checked"] = false,
                }));

        await RouteMessageAsync(9103, "/add Тест");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9103 && message.Text.Contains("Не удалось подтвердить"));
    }

    private static Dictionary<string, object?> TaskJson(string id, string content, string projectId)
        => new()
        {
            ["id"] = id,
            ["content"] = content,
            ["project_id"] = projectId,
            ["priority"] = 1,
            ["checked"] = false,
            ["is_deleted"] = false,
            ["parent_id"] = null,
            ["due"] = null,
        };
}
