namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Enums;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class OAuthCallbackTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Callback_Success_StoresEncryptedBinding_AndConsumesState()
    {
        var user = await SeedUserAsync(1001);
        var state = "state-success-1001";
        await SeedAuthorizationRequestAsync(user, state);

        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["access_token"] = "plain-access-token",
                    ["token_type"] = "Bearer",
                    ["expires_in"] = 3600,
                    ["refresh_token"] = "plain-refresh-token",
                    ["scope"] = "data:read_write",
                }));

        WireMock
            .Given(Request.Create().WithPath("/api/v1/user").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["id"] = "todoist-42",
                    ["full_name"] = "Тестовый аккаунт",
                }));

        var response = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=test-code");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("Готово");

        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.Status.Should().Be(TodoistBindingStatus.Active);
        binding.DisplayName.Should().Be("Тестовый аккаунт");
        binding.AccessTokenProtected.Should().NotContain("plain-access-token");
        binding.RefreshTokenProtected.Should().NotContain("plain-refresh-token");
        (await dbContext.TodoistAuthorizationRequests.CountAsync()).Should().Be(0);

        var replay = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=test-code");
        replay.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
        (await dbContext.TodoistBindings.CountAsync()).Should().Be(1);
    }

    [IntegrationFact]
    public async Task Callback_ExpiredState_ReturnsInvalidLinkPage()
    {
        var user = await SeedUserAsync(1002);
        var state = "state-expired-1002";
        await SeedAuthorizationRequestAsync(user, state, DateTimeOffset.UtcNow.AddMinutes(-1));

        var response = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=test-code");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);

        await using var dbContext = CreateDbContext();
        (await dbContext.TodoistBindings.CountAsync()).Should().Be(0);
    }
}