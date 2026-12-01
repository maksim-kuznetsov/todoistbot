namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class FailureMatrixTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task RefreshServerError_MarksBindingInvalid()
    {
        var user = await SeedUserAsync(7001);
        await SeedBindingAsync(user, accessExpiresAtUtc: DateTimeOffset.UtcNow.AddMinutes(-5));

        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(500));

        await using var scope = Factory.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<TodoistTokenManager>();

        var result = await manager.GetValidAccessTokenAsync(TelegramUserId.From(7001), CancellationToken.None);

        result.IsFailure.Should().BeTrue();

        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.Status.Should().Be(TodoistBindingStatus.Invalid);
    }

    [IntegrationFact]
    public async Task RefreshRateLimited_KeepsBindingActive()
    {
        var user = await SeedUserAsync(7002);
        await SeedBindingAsync(user, accessExpiresAtUtc: DateTimeOffset.UtcNow.AddMinutes(-5));

        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(429));

        await using var scope = Factory.Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<TodoistTokenManager>();

        var result = await manager.GetValidAccessTokenAsync(TelegramUserId.From(7002), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistErrors.RateLimited.Code);

        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.Status.Should().Be(TodoistBindingStatus.Active);
    }

    [IntegrationFact]
    public async Task PendingAuthorization_SurvivesRestartEquivalentScope()
    {
        var user = await SeedUserAsync(7003);
        var state = "state-restart-7003";
        await SeedAuthorizationRequestAsync(user, state);

        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<ITodoistAuthorizationRequestRepository>();
            var pending = await repository.GetByStateHashAsync(SecureToken.Hash(state), CancellationToken.None);
            pending.Should().NotBeNull();
            pending!.UserId.Should().Be(user.Id);
        }

        await using var newScope = Factory.Services.CreateAsyncScope();
        var newRepository = newScope.ServiceProvider.GetRequiredService<ITodoistAuthorizationRequestRepository>();
        (await newRepository.GetByStateHashAsync(SecureToken.Hash(state), CancellationToken.None)).Should().NotBeNull();
    }
}