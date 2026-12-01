namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class RevokeTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task ConfirmedUnlink_RevokesAccess_AndDeletesBinding()
    {
        var user = await SeedUserAsync(4001);
        var binding = await SeedBindingAsync(user);
        var token = SecureToken.CreateConfirmationToken();

        await using (var setupDb = CreateDbContext())
        {
            var stored = await setupDb.TodoistBindings
                .Include(item => item.User)
                .SingleAsync(item => item.Id == binding.Id);
            stored.UnlinkRequestTokenHash = SecureToken.Hash(token);
            stored.UnlinkRequestExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10);
            stored.User.State = DialogState.AwaitingUnlinkConfirmation;
            await setupDb.SaveChangesAsync();
        }

        WireMock
            .Given(Request.Create().WithPath("/api/v1/revoke").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(200));

        await using var scope = Factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UnlinkCallbackHandler>();
        var callback = new TelegramCallback("cb-1", $"td:unlink:ok:{token}", null);

        var result = await handler.HandleAsync(
            new TelegramUserProfile(TelegramUserId.From(4001), "tester", "Тест"),
            callback,
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();

        await using var dbContext = CreateDbContext();
        (await dbContext.TodoistBindings.CountAsync(item => item.UserId == user.Id)).Should().Be(0);
        WireMock.LogEntries.Should().Contain(
            entry => entry.RequestMessage != null && entry.RequestMessage.Path == "/api/v1/revoke");
    }

    [IntegrationFact]
    public async Task RevokeFailure_StillDeletesLocalBinding()
    {
        var user = await SeedUserAsync(4002);
        var binding = await SeedBindingAsync(user);
        var token = SecureToken.CreateConfirmationToken();

        await using (var setupDb = CreateDbContext())
        {
            var stored = await setupDb.TodoistBindings
                .Include(item => item.User)
                .SingleAsync(item => item.Id == binding.Id);
            stored.UnlinkRequestTokenHash = SecureToken.Hash(token);
            stored.UnlinkRequestExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10);
            stored.User.State = DialogState.AwaitingUnlinkConfirmation;
            await setupDb.SaveChangesAsync();
        }

        WireMock
            .Given(Request.Create().WithPath("/api/v1/revoke").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(500));

        await using var scope = Factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<UnlinkCallbackHandler>();

        var result = await handler.HandleAsync(
            new TelegramUserProfile(TelegramUserId.From(4002), "tester", "Тест"),
            new TelegramCallback("cb-2", $"td:unlink:ok:{token}", null),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();

        await using var dbContext = CreateDbContext();
        (await dbContext.TodoistBindings.CountAsync(item => item.UserId == user.Id)).Should().Be(0);
    }
}