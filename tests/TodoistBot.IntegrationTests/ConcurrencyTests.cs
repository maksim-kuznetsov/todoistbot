namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class ConcurrencyTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task ParallelCallbacks_WithSameState_CreateOnlyOneBinding()
    {
        var user = await SeedUserAsync(6001);
        var state = "state-parallel-6001";
        await SeedAuthorizationRequestAsync(user, state);

        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["access_token"] = "access",
                ["token_type"] = "Bearer",
                ["expires_in"] = 3600,
                ["refresh_token"] = "refresh",
                ["scope"] = "data:read_write",
            }));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/user").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["id"] = "todoist-1",
                ["full_name"] = "Аккаунт",
            }));

        var url = $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=code";
        var responses = await Task.WhenAll(
            Client.GetAsync(url),
            Client.GetAsync(url),
            Client.GetAsync(url));

        responses.Count(response => response.StatusCode == System.Net.HttpStatusCode.OK).Should().Be(1);
        responses.Count(response => response.StatusCode == System.Net.HttpStatusCode.BadRequest).Should().Be(2);

        await using var dbContext = CreateDbContext();
        (await dbContext.TodoistBindings.CountAsync(item => item.UserId == user.Id)).Should().Be(1);
    }
}