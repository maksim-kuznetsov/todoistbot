namespace TodoistBot.Infrastructure.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.ValueObjects;

/// <summary>Реализация доступа к привязкам Todoist на EF Core.</summary>
public sealed class TodoistBindingRepository : ITodoistBindingRepository
{
    private readonly AppDbContext _dbContext;

    public TodoistBindingRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task<TodoistBinding?> GetByTelegramUserIdAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken)
        => _dbContext.TodoistBindings
            .Include(binding => binding.User)
            .FirstOrDefaultAsync(binding => binding.User.TelegramUserId == telegramUserId.Value, cancellationToken);

    public Task<TodoistBinding?> GetByUserIdAsync(int userId, CancellationToken cancellationToken)
        => _dbContext.TodoistBindings
            .Include(binding => binding.User)
            .FirstOrDefaultAsync(binding => binding.UserId == userId, cancellationToken);

    public void Add(TodoistBinding binding) => _dbContext.TodoistBindings.Add(binding);

    public void Remove(TodoistBinding binding) => _dbContext.TodoistBindings.Remove(binding);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _dbContext.SaveChangesAsync(cancellationToken);
}