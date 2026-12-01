namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TaskLogsPrivacyTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task TaskOperations_DoNotWriteSecretsOrTaskContentToLogs()
    {
        const string secretTitle = "СЕКРЕТНОЕ_НАЗВАНИЕ_ЗАДАЧИ";
        const string secretProject = "СЕКРЕТНЫЙ_ПРОЕКТ";
        const string secretDue = "2026-12-31";
        var user = await SeedUserAsync(9601);
        await SeedBindingAsync(user);

        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["id"] = "task-secret-1",
                            ["content"] = secretTitle,
                            ["project_id"] = "project-secret",
                            ["priority"] = 4,
                            ["checked"] = false,
                            ["is_deleted"] = false,
                            ["due"] = new Dictionary<string, object?>
                            {
                                ["date"] = secretDue,
                                ["timezone"] = null,
                                ["is_recurring"] = false,
                            },
                        },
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
                            ["id"] = "project-secret",
                            ["name"] = secretProject,
                            ["inbox_project"] = false,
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
                    ["id"] = "task-secret-2",
                    ["content"] = secretTitle,
                    ["project_id"] = "inbox",
                    ["priority"] = 1,
                    ["checked"] = false,
                }));

        await RouteMessageAsync(9601, "/tasks");
        await RouteMessageAsync(9601, "/add " + secretTitle);

        var logText = ReadLogs();
        if (logText is null)
        {
            return;
        }

        logText.Should().NotContain(secretTitle);
        logText.Should().NotContain(secretProject);
        logText.Should().NotContain(secretDue);
        logText.Should().NotContain("test-access-token");
        logText.Should().NotContain("test-refresh-token");
        logText.Should().NotContain("Bearer ");
        logText.Should().NotContain("task-secret-1");
    }
}
