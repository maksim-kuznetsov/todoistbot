namespace TodoistBot.IntegrationTests.Projects;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TodoistBot.IntegrationTests.Infrastructure;

/// <summary>Persistence `User.SelectedProjectId`, per-user, nullable. data-model.md. Principle II/VII. Skipped без Docker.</summary>
public sealed class SelectedProjectPersistenceTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task SelectedProjectId_SavesAndReads_PerUser_Nullable()
    {
        var u1 = await SeedUserAsync(9201);
        var u2 = await SeedUserAsync(9202);

        // data-model.md User.SelectedProjectId: nullable string, per `User.TelegramUserId`, не секрет, без FK.
        await using (var db = CreateDbContext())
        {
            var user = await db.Users.FirstAsync(u => u.TelegramUserId == u1.TelegramUserId);
            user.SelectedProjectId = "p1";
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            var a = await db.Users.AsNoTracking().FirstAsync(u => u.TelegramUserId == u1.TelegramUserId);
            var b = await db.Users.AsNoTracking().FirstAsync(u => u.TelegramUserId == u2.TelegramUserId);
            a.SelectedProjectId.Should().Be("p1");
            b.SelectedProjectId.Should().BeNull();
        }

        // Сброс → null.
        await using (var db = CreateDbContext())
        {
            var user = await db.Users.FirstAsync(u => u.TelegramUserId == u1.TelegramUserId);
            user.SelectedProjectId = null;
            await db.SaveChangesAsync();
        }

        await using (var db = CreateDbContext())
        {
            var a = await db.Users.AsNoTracking().FirstAsync(u => u.TelegramUserId == u1.TelegramUserId);
            a.SelectedProjectId.Should().BeNull();
        }
    }
}
