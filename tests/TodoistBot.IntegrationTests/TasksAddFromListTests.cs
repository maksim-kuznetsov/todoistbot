namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TasksAddFromListTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task AddFromList_CreatesTaskAndRefreshesSameMessage()
    {
        var user = await SeedUserAsync(9201);
        await SeedBindingAsync(user);
        ConfigureListResponses();

        await RouteMessageAsync(9201, "/tasks");
        var list = Sender.RichMessages.Last(message => message.UserId.Value == 9201);

        await RouteCallbackAsync(9201, "td:tasks:add", list.MessageId);
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("текст задачи"));

        await RouteMessageAsync(9201, "Купить молоко", messageId: 777);

        Sender.DeletedMessages.Should().Contain(entry =>
            entry.UserId.Value == 9201 && entry.MessageId == 777);
        Sender.RichEdits.Should().Contain(edit =>
            edit.UserId.Value == 9201
            && edit.MessageId == list.MessageId
            && edit.Text.Contains("Купить молоко"));
        Sender.RichMessages.Count(message => message.UserId.Value == 9201).Should().Be(1);
    }

    [IntegrationFact]
    public async Task AddFromList_StaleSnapshot_RebuildsInSameMessage()
    {
        var user = await SeedUserAsync(9202);
        await SeedBindingAsync(user);
        ConfigureListResponses();

        await RouteCallbackAsync(9202, "td:tasks:add", 777);
        await RouteMessageAsync(9202, "Купить молоко", messageId: 888);

        Sender.DeletedMessages.Should().Contain(entry =>
            entry.UserId.Value == 9202 && entry.MessageId == 888);
        Sender.RichEdits.Should().Contain(edit =>
            edit.UserId.Value == 9202
            && edit.MessageId == 777
            && edit.Text.Contains("Купить молоко"));
        Sender.RichMessages.Count(message => message.UserId.Value == 9202).Should().Be(0);
    }

    private void ConfigureListResponses()
    {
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
