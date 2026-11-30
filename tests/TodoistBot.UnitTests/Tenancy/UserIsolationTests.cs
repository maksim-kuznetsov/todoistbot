namespace TodoistBot.UnitTests.Tenancy;

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.Infrastructure.Persistence;
using TodoistBot.Infrastructure.Persistence.Repositories;

/// <summary>
/// Проверяет изоляцию данных между разными <see cref="TelegramUserId"/> (принцип II конституции).
/// </summary>
public sealed class UserIsolationTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private AppDbContext _dbContext = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new AppDbContext(options);
        await _dbContext.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _dbContext.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task GetByTelegramUserIdAsync_ReturnsOnlyOwnRecord()
    {
        await using (var seed = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options))
        {
            seed.Users.Add(new User { TelegramUserId = 100, FirstName = "Первый", CreatedAtUtc = DateTimeOffset.UtcNow, State = DialogState.None });
            seed.Users.Add(new User { TelegramUserId = 200, FirstName = "Второй", CreatedAtUtc = DateTimeOffset.UtcNow, State = DialogState.None });
            await seed.SaveChangesAsync();
        }

        var repository = new UserRepository(_dbContext);

        var first = await repository.GetByTelegramUserIdAsync(TelegramUserId.From(100), CancellationToken.None);
        var unknown = await repository.GetByTelegramUserIdAsync(TelegramUserId.From(999), CancellationToken.None);

        first.Should().NotBeNull();
        first!.FirstName.Should().Be("Первый");
        unknown.Should().BeNull();
    }

    [Fact]
    public async Task UniqueIndex_RejectsDuplicateTelegramUserId()
    {
        _dbContext.Users.Add(new User { TelegramUserId = 100, FirstName = "Первый", CreatedAtUtc = DateTimeOffset.UtcNow, State = DialogState.None });
        await _dbContext.SaveChangesAsync();

        _dbContext.Users.Add(new User { TelegramUserId = 100, FirstName = "Дубликат", CreatedAtUtc = DateTimeOffset.UtcNow, State = DialogState.None });

        var act = async () => await _dbContext.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }
}
