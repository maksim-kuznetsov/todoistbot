namespace TodoistBot.Infrastructure.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

/// <summary>Реализация доступа к пользователям на EF Core.</summary>
public sealed class UserRepository : IUserRepository
{
    private readonly AppDbContext _dbContext;

    public UserRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<User?> GetByTelegramUserIdAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
        => _dbContext.Users
            .FirstOrDefaultAsync(user => user.TelegramUserId == telegramUserId.Value, cancellationToken);

    public void Add(User user) => _dbContext.Users.Add(user);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _dbContext.SaveChangesAsync(cancellationToken);
}
