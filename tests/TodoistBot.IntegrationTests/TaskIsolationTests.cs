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

        var messageA = Sender.KeyboardMessages.Last(item => item.UserId.Value == 9501);
        var messageB = Sender.KeyboardMessages.Last(item => item.UserId.Value == 9502);
        messageA.Text.Should().Contain("Задача A").And.NotContain("Задача B");
        messageB.Text.Should().Contain("Задача B").And.NotContain("Задача A");

        var taskAButton = messageA.ButtonRows.SelectMany(row => row)
            .Single(button => button.Text == "Выполнить 1");
        await RouteCallbackAsync(9502, taskAButton.CallbackData, messageB.MessageId);

        Sender.Answers.Should().Contain(answer => answer.Text.Contains("не найдена в этом списке"));
        WireMock.LogEntries
            .Where(entry => entry.RequestMessage != null
                && entry.RequestMessage.Path.Contains("/api/v1/tasks/task-a/close", StringComparison.Ordinal))
            .Should().BeEmpty();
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
