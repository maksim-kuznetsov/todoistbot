namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TaskIsolationTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Tasks_TwoUsers_SeeOnlyTheirOwnTasksAndCannotCompleteForeignTask()
    {
        var userA = await SeedUserAsync(9501);
        var userB = await SeedUserAsync(9502);
        await SeedBindingAsync(userA, accessToken: "token-a", refreshToken: "refresh-a");
        await SeedBindingAsync(userB, accessToken: "token-b", refreshToken: "refresh-b");

        ConfigureTasks("token-a", "task-a", "Задача A");
        ConfigureTasks("token-b", "task-b", "Задача B");
        ConfigureProjects();

        await RouteMessageAsync(9501, "/tasks");
        await RouteMessageAsync(9502, "/tasks");

        var messageA = Sender.RichMessages.Last(item => item.UserId.Value == 9501);
        var messageB = Sender.RichMessages.Last(item => item.UserId.Value == 9502);
        messageA.Text.Should().Contain("Задача A").And.NotContain("Задача B");
        messageB.Text.Should().Contain("Задача B").And.NotContain("Задача A");

        var taskAButton = messageA.ButtonRows.SelectMany(row => row)
            .Single(button => button.Text == "⬜ Задача A");
        await RouteCallbackAsync(9502, taskAButton.CallbackData, messageB.MessageId);

        Sender.Answers.Should().Contain(answer => answer.Text.Contains("не найдена в этом списке"));
        WireMock.LogEntries
            .Where(entry => entry.RequestMessage != null
                && entry.RequestMessage.Path.Contains("/api/v1/tasks/task-a/close", StringComparison.Ordinal))
            .Should().BeEmpty();
    }

    [IntegrationFact]
    public async Task Tasks_TwoUsers_TreesAreIsolated()
    {
        var userA = await SeedUserAsync(9503);
        var userB = await SeedUserAsync(9504);
        await SeedBindingAsync(userA, accessToken: "token-a2", refreshToken: "refresh-a2");
        await SeedBindingAsync(userB, accessToken: "token-b2", refreshToken: "refresh-b2");

        ConfigureNestedTasks("token-a2", "p-a", "Родитель A", "c-a", "Дочерняя A");
        ConfigureNestedTasks("token-b2", "p-b", "Родитель B", "c-b", "Дочерняя B");
        ConfigureProjects();

        await RouteMessageAsync(9503, "/tasks");
        await RouteMessageAsync(9504, "/tasks");

        var messageA = Sender.RichMessages.Last(item => item.UserId.Value == 9503);
        var messageB = Sender.RichMessages.Last(item => item.UserId.Value == 9504);

        messageA.Text.Should().Contain("Родитель A").And.Contain("Дочерняя A").And.NotContain("Родитель B");
        messageB.Text.Should().Contain("Родитель B").And.Contain("Дочерняя B").And.NotContain("Родитель A");
        messageA.Text.Split('\n').Single(line => line.Contains("Дочерняя A"))
            .Should().Contain("\u00A0\u00A0");
    }

    [IntegrationFact]
    public async Task Tasks_Refresh_ForeignMessage_RebuildsOwnListWithoutLeaking()
    {
        var userA = await SeedUserAsync(9505);
        var userB = await SeedUserAsync(9506);
        await SeedBindingAsync(userA, accessToken: "token-a3", refreshToken: "refresh-a3");
        await SeedBindingAsync(userB, accessToken: "token-b3", refreshToken: "refresh-b3");

        ConfigureTasks("token-a3", "task-a", "Задача A");
        ConfigureTasks("token-b3", "task-b", "Задача B");
        ConfigureProjects();

        await RouteMessageAsync(9505, "/tasks");

        var messageA = Sender.RichMessages.Last(item => item.UserId.Value == 9505);
        var refreshA = messageA.ButtonRows.SelectMany(row => row).Single(button => button.Text == "🔄 Обновить");
        await RouteCallbackAsync(9506, refreshA.CallbackData, messageA.MessageId);

        // Список перестраивается из данных пользователя B (его токен), а не из чужого снимка A.
        Sender.RichEdits.Should().Contain(edit =>
            edit.UserId.Value == 9506
            && edit.MessageId == messageA.MessageId
            && edit.Text.Contains("Задача B")
            && !edit.Text.Contains("Задача A"));
        Sender.Answers.Should().NotContain(answer => answer.Text.Contains("устарел"));
    }

    [IntegrationFact]
    public async Task Add_DoesNotTouchAnotherUsersOpenList()
    {
        var userA = await SeedUserAsync(9507);
        var userB = await SeedUserAsync(9508);
        await SeedBindingAsync(userA, accessToken: "token-a4", refreshToken: "refresh-a4");
        await SeedBindingAsync(userB, accessToken: "token-b4", refreshToken: "refresh-b4");
        ConfigureTasks("token-a4", "task-a", "Задача A");
        ConfigureTasks("token-b4", "task-b", "Задача B");
        ConfigureProjects();

        await RouteMessageAsync(9507, "/tasks");
        var messageA = Sender.RichMessages.Last(item => item.UserId.Value == 9507);

        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["id"] = "task-new",
                    ["content"] = "Новая",
                    ["project_id"] = "inbox",
                    ["priority"] = 1,
                    ["checked"] = false,
                }));

        await RouteMessageAsync(9508, "/add Новая", messageId: 777);

        // Список пользователя A не редактировался чужим /add.
        Sender.RichEdits.Should().NotContain(edit => edit.MessageId == messageA.MessageId);
    }

    private void ConfigureTasks(string accessToken, string taskId, string content)
    {
        WireMock
            .Given(Request.Create()
                .WithPath("/api/v1/tasks")
                .UsingGet()
                .WithHeader("Authorization", $"Bearer {accessToken}"))
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["id"] = taskId,
                            ["content"] = content,
                            ["project_id"] = "inbox",
                            ["priority"] = 1,
                            ["checked"] = false,
                            ["is_deleted"] = false,
                            ["due"] = null,
                        },
                    },
                    ["next_cursor"] = null!,
                }));
    }

    private void ConfigureNestedTasks(
        string accessToken,
        string parentId,
        string parentContent,
        string childId,
        string childContent)
    {
        WireMock
            .Given(Request.Create()
                .WithPath("/api/v1/tasks")
                .UsingGet()
                .WithHeader("Authorization", $"Bearer {accessToken}"))
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["id"] = parentId,
                            ["content"] = parentContent,
                            ["project_id"] = "inbox",
                            ["priority"] = 1,
                            ["checked"] = false,
                            ["is_deleted"] = false,
                            ["parent_id"] = null,
                            ["due"] = null,
                        },
                        new Dictionary<string, object?>
                        {
                            ["id"] = childId,
                            ["content"] = childContent,
                            ["project_id"] = "inbox",
                            ["priority"] = 1,
                            ["checked"] = false,
                            ["is_deleted"] = false,
                            ["parent_id"] = parentId,
                            ["due"] = null,
                        },
                    },
                    ["next_cursor"] = null!,
                }));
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
                    },
                    ["next_cursor"] = null!,
                }));
    }
}
