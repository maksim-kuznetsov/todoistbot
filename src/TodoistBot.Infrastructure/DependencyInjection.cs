namespace TodoistBot.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Infrastructure.Concurrency;
using TodoistBot.Infrastructure.Configuration;
using TodoistBot.Infrastructure.Persistence;
using TodoistBot.Infrastructure.Persistence.Repositories;

/// <summary>Регистрация инфраструктурных сервисов.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var databaseOptions = configuration
            .GetSection(DatabaseOptions.SectionName)
            .Get<DatabaseOptions>() ?? new DatabaseOptions();

        services.AddDbContext<AppDbContext>(options =>
        {
            switch (databaseOptions.Provider?.ToLowerInvariant())
            {
                case "postgres":
                case "postgresql":
                    options.UseNpgsql(databaseOptions.ConnectionString);
                    break;
                default:
                    options.UseSqlite(databaseOptions.ConnectionString);
                    break;
            }
        });

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddSingleton<ITelegramUserLock, TelegramUserLock>();

        return services;
    }

    /// <summary>Применить миграции БД. Вызывается на старте приложения в среде разработки.</summary>
    public static async Task ApplyMigrationsAsync(this IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        using var scope = serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
