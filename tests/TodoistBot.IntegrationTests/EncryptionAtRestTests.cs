namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Abstractions;
using TodoistBot.IntegrationTests.Infrastructure;

public sealed class EncryptionAtRestTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Binding_Tokens_AreProtectedInDatabase()
    {
        var user = await SeedUserAsync(2001);
        await SeedBindingAsync(user, "secret-access", "secret-refresh");

        await using var dbContext = CreateDbContext();
        var rawAccess = await dbContext.TodoistBindings
            .Where(binding => binding.UserId == user.Id)
            .Select(binding => binding.AccessTokenProtected)
            .SingleAsync();

        var rawRefresh = await dbContext.TodoistBindings
            .Where(binding => binding.UserId == user.Id)
            .Select(binding => binding.RefreshTokenProtected)
            .SingleAsync();

        rawAccess.Should().NotContain("secret-access");
        rawRefresh.Should().NotContain("secret-refresh");

        await using var scope = Factory.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<ITodoistTokenProtector>();
        protector.UnprotectAccess(rawAccess).Should().Be("secret-access");
        protector.UnprotectRefresh(rawRefresh).Should().Be("secret-refresh");
    }
}