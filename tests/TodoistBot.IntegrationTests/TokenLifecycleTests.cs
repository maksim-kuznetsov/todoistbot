namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TokenLifecycleTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task ExpiredAccessToken_IsRefreshed_AndRotationPersisted()
    {
        var user = await SeedUserAsync(3001);
        await SeedBindingAsync(
            user,
            accessExpiresAtUtc: DateTimeOffset.UtcNow.AddMinutes(-5));

        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["access_token"] = "new-access",
                    ["token_type"] = "Bearer",
                    ["expires_in"] = 3600,
                    ["refresh_token"] = "new-refresh",
                    ["scope"] = "data:read_write",
                }));

        await using var scope = Factory.Services.CreateAsyncScope();
        var tokenManager = scope.ServiceProvider.GetRequiredService<TodoistTokenManager>();

        var result = await tokenManager.GetValidAccessTokenAsync(TelegramUserId.From(3001), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("new-access");

        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.AccessTokenProtected.Should().NotContain("new-access");

        var protector = scope.ServiceProvider.GetRequiredService<ITodoistTokenProtector>();
        protector.UnprotectRefresh(binding.RefreshTokenProtected).Should().Be("new-refresh");
        binding.Status.Should().Be(TodoistBindingStatus.Active);
    }

    [IntegrationFact]
    public async Task InvalidGrant_MarksBindingInvalid()
    {
        var user = await SeedUserAsync(3002);
        await SeedBindingAsync(
            user,
            accessExpiresAtUtc: DateTimeOffset.UtcNow.AddMinutes(-5));

        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create()
                .WithStatusCode(400)
                .WithBodyAsJson(new { error = "invalid_grant" }));

        await using var scope = Factory.Services.CreateAsyncScope();
        var tokenManager = scope.ServiceProvider.GetRequiredService<TodoistTokenManager>();

        var result = await tokenManager.GetValidAccessTokenAsync(TelegramUserId.From(3002), CancellationToken.None);

        result.IsFailure.Should().BeTrue();

        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.Status.Should().Be(TodoistBindingStatus.Invalid);
    }
}