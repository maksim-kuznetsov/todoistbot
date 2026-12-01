namespace TodoistBot.UnitTests.Persistence;

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Infrastructure.Persistence;
using TodoistBot.Infrastructure.Persistence.Repositories;

public sealed class TodoistAuthorizationRequestRepositoryTests
{
    [Fact]
    public async Task DeleteExpired_WorksWithSqliteDateTimeOffset()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var dbContext = new AppDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var user = new User
        {
            TelegramUserId = 501,
            FirstName = "Тест",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            State = DialogState.None,
        };
        var anotherUser = new User
        {
            TelegramUserId = 503,
            FirstName = "Второй",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            State = DialogState.None,
        };
        dbContext.Users.AddRange(user, anotherUser);
        await dbContext.SaveChangesAsync();

        var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        dbContext.TodoistAuthorizationRequests.AddRange(
            new TodoistAuthorizationRequest
            {
                UserId = user.Id,
                StateHash = "EXPIRED",
                CreatedAtUtc = now.AddMinutes(-20),
                ExpiresAtUtc = now.AddMinutes(-1),
            },
            new TodoistAuthorizationRequest
            {
                UserId = anotherUser.Id,
                StateHash = "VALID",
                CreatedAtUtc = now.AddMinutes(-1),
                ExpiresAtUtc = now.AddMinutes(10),
            });
        await dbContext.SaveChangesAsync();

        var repository = new TodoistAuthorizationRequestRepository(dbContext);
        var deleted = await repository.DeleteExpiredAsync(now, CancellationToken.None);

        deleted.Should().Be(1);
        (await dbContext.TodoistAuthorizationRequests.Select(request => request.StateHash).ToListAsync())
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be("VALID");
    }

    [Fact]
    public async Task TryConsume_DeletesExactlyOneRequest()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var dbContext = new AppDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var user = new User
        {
            TelegramUserId = 502,
            FirstName = "Тест",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            State = DialogState.None,
        };
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        dbContext.TodoistAuthorizationRequests.Add(new TodoistAuthorizationRequest
        {
            UserId = user.Id,
            StateHash = "HASH",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10),
        });
        await dbContext.SaveChangesAsync();

        var repository = new TodoistAuthorizationRequestRepository(dbContext);

        var first = await repository.TryConsumeAsync("HASH", DateTimeOffset.UtcNow, CancellationToken.None);
        var second = await repository.TryConsumeAsync("HASH", DateTimeOffset.UtcNow, CancellationToken.None);

        first.Should().BeTrue();
        second.Should().BeFalse();
        (await dbContext.TodoistAuthorizationRequests.CountAsync()).Should().Be(0);
    }
}