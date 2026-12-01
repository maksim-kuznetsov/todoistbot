namespace TodoistBot.UnitTests.Tenancy;

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.Infrastructure.Persistence;
using TodoistBot.Infrastructure.Persistence.Repositories;

public sealed class TodoistIsolationTests
{
    [Fact]
    public async Task BindingRepository_FiltersByTelegramUserId()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var dbContext = new AppDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var firstUser = new User
        {
            TelegramUserId = 100,
            FirstName = "Первый",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            State = DialogState.None,
        };
        var secondUser = new User
        {
            TelegramUserId = 200,
            FirstName = "Второй",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            State = DialogState.None,
        };

        dbContext.Users.AddRange(firstUser, secondUser);
        await dbContext.SaveChangesAsync();

        dbContext.TodoistBindings.AddRange(
            CreateBinding(firstUser.Id, "Первый аккаунт"),
            CreateBinding(secondUser.Id, "Второй аккаунт"));
        await dbContext.SaveChangesAsync();

        var repository = new TodoistBindingRepository(dbContext);

        var firstBinding = await repository.GetByTelegramUserIdAsync(
            TelegramUserId.From(100),
            CancellationToken.None);
        var secondBinding = await repository.GetByTelegramUserIdAsync(
            TelegramUserId.From(200),
            CancellationToken.None);
        var missing = await repository.GetByTelegramUserIdAsync(
            TelegramUserId.From(300),
            CancellationToken.None);

        firstBinding.Should().NotBeNull();
        firstBinding!.DisplayName.Should().Be("Первый аккаунт");
        secondBinding.Should().NotBeNull();
        secondBinding!.DisplayName.Should().Be("Второй аккаунт");
        missing.Should().BeNull();
    }

    private static TodoistBinding CreateBinding(int userId, string displayName)
        => new()
        {
            UserId = userId,
            TodoistUserId = "todoist-" + userId,
            DisplayName = displayName,
            AccessTokenProtected = "protected-access",
            RefreshTokenProtected = "protected-refresh",
            AccessTokenExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1),
            GrantedScopes = "data:read_write",
            LinkedAtUtc = DateTimeOffset.UtcNow,
            LastValidatedAtUtc = DateTimeOffset.UtcNow,
            Status = TodoistBindingStatus.Active,
            Version = 1,
        };
}