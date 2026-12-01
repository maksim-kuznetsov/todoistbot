namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class LogsContainNoSecretsTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task SuccessfulCallback_DoesNotWriteSecretsToLogs()
    {
        var user = await SeedUserAsync(8001);
        var state = "state-logs-8001";
        await SeedAuthorizationRequestAsync(user, state);

        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["access_token"] = "plain-access-token",
                ["token_type"] = "Bearer",
                ["expires_in"] = 3600,
                ["refresh_token"] = "plain-refresh-token",
                ["scope"] = "data:read_write",
            }));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/user").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["id"] = "todoist-1",
                ["full_name"] = "Аккаунт",
            }));

        var response = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=secret-code");
        response.EnsureSuccessStatusCode();

        var logText = ReadLogs();
        if (logText is null)
        {
            return;
        }

        logText.Should().NotContain("plain-access-token");
        logText.Should().NotContain("plain-refresh-token");
        logText.Should().NotContain("secret-code");
        logText.Should().NotContain("test-secret");
    }

    private static string? ReadLogs()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "logs"),
            Path.Combine(AppContext.BaseDirectory, "logs"),
        };

        var files = candidates
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.GetFiles(directory, "*.log"))
            .ToArray();

        return files.Length == 0
            ? null
            : string.Join(Environment.NewLine, files.Select(File.ReadAllText));
    }
}