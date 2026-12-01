namespace TodoistBot.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Entities;

/// <summary>Контекст EF Core.</summary>
public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<TodoistBinding> TodoistBindings => Set<TodoistBinding>();

    public DbSet<TodoistAuthorizationRequest> TodoistAuthorizationRequests => Set<TodoistAuthorizationRequest>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
