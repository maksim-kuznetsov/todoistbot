namespace TodoistBot.IntegrationTests.Projects;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TodoistBot.IntegrationTests.Infrastructure;

/// <summary>FR-021/SC-007 + Principle II: per-`TelegramUserId`; no cross-tenant. Skipped без Docker.</summary>
public sealed class ProjectIsolationTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task SelectedProject_NotVisible_ToOtherUser()
    {
        var a = await SeedUserAsync(9501);
        var b = await SeedUserAsync(9502);

        await using (var db = CreateDbContext())
        {
            var user = await db.Users.FirstAsync(u => u.TelegramUserId == a.TelegramUserId);
            user.SelectedProjectId = "p1";
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            var aSel = await db.Users.AsNoTracking().Where(u => u.TelegramUserId == a.TelegramUserId).Select(u => u.SelectedProjectId).FirstAsync();
            var bSel = await db.Users.AsNoTracking().Where(u => u.TelegramUserId == b.TelegramUserId).Select(u => u.SelectedProjectId).FirstAsync();
            aSel.Should().Be("p1");
            bSel.Should().BeNull();
        }
    }
}
