namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class EdgeCasesTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task AccessDenied_DoesNotCreateBinding()
    {
        var user = await SeedUserAsync(5001);
        var state = "state-denied-5001";
        await SeedAuthorizationRequestAsync(user, state);

        var response = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&error=access_denied");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);

        await using var dbContext = CreateDbContext();
        (await dbContext.TodoistBindings.CountAsync()).Should().Be(0);
        (await dbContext.TodoistAuthorizationRequests.CountAsync()).Should().Be(0);
    }

    [IntegrationFact]
    public async Task StateOfAnotherUser_BindsOnlyItsOwner()
    {
        var owner = await SeedUserAsync(5002);
        var other = await SeedUserAsync(5003);
        var state = "state-owner-5002";
        await SeedAuthorizationRequestAsync(owner, state);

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
                ["id"] = "todoist-owner",
                ["full_name"] = "Владелец",
            }));

        var response = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=code");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);

        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync();
        binding.UserId.Should().Be(owner.Id);
        binding.UserId.Should().NotBe(other.Id);
    }

    [IntegrationFact]
    public async Task ReusedState_SecondCallbackIsRejected()
    {
        var user = await SeedUserAsync(5004);
        var state = "state-reuse-5004";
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

        var first = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=code");
        var second = await Client.GetAsync(
            $"/todoist/oauth/callback?state={Uri.EscapeDataString(state)}&code=code");

        first.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        second.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);

        await using var dbContext = CreateDbContext();
        (await dbContext.TodoistBindings.CountAsync()).Should().Be(1);
    }
}