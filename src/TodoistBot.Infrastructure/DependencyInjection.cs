namespace TodoistBot.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;
using TodoistBot.Domain.Abstractions;
using TodoistBot.Infrastructure.Caching;
using TodoistBot.Infrastructure.Concurrency;
using TodoistBot.Infrastructure.Configuration;
using TodoistBot.Infrastructure.Persistence;
using TodoistBot.Infrastructure.Persistence.Repositories;
using TodoistBot.Infrastructure.Security;
using TodoistBot.Infrastructure.Todoist;

/// <summary>Регистрация инфраструктурных сервисов.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var databaseOptions = configuration
            .GetSection(DatabaseOptions.SectionName)
            .Get<DatabaseOptions>() ?? new DatabaseOptions();

        // Нормализуем и валидируем провайдер явно: иначе опечатка (например, «Postgre»)
        // молча уходила бы в ветку SQLite и приложение стартовало бы на пустой локальной БД.
        var provider = databaseOptions.Provider?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(databaseOptions.ConnectionString))
        {
            throw new InvalidOperationException(
                "Не задана строка подключения Database:ConnectionString.");
        }

        if (provider is not ("postgres" or "postgresql" or "sqlite" or "" or null))
        {
            throw new InvalidOperationException(
                $"Неизвестный Database:Provider '{databaseOptions.Provider}'. "
                + "Допустимые значения: Sqlite, Postgres.");
        }

        services.AddDbContext<AppDbContext>(options =>
        {
            switch (provider)
            {
                case "postgres":
                case "postgresql":
                    options.UseNpgsql(
                        databaseOptions.ConnectionString,
                        npgsql => npgsql.MigrationsAssembly("TodoistBot.Migrations.Postgres"));
                    break;
                default:
                    options.UseSqlite(databaseOptions.ConnectionString);
                    break;
            }
        });

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ITodoistBindingRepository, TodoistBindingRepository>();
        services.AddScoped<ITodoistAuthorizationRequestRepository, TodoistAuthorizationRequestRepository>();
        services.AddSingleton<ITelegramUserLock, TelegramUserLock>();
        services.AddSingleton<ITodoistTokenProtector, DataProtectionTodoistTokenProtector>();
        services.AddMemoryCache();
        services.AddSingleton<ITaskListViewStore, MemoryTaskListViewStore>();
        services.AddSingleton<ITaskAddTargetStore, MemoryTaskAddTargetStore>();

        services.AddHttpClient<ITodoistOAuthClient, TodoistOAuthClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddHttpClient<ITodoistApiClient, TodoistApiClient>()
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 3;
                options.Retry.DisableForUnsafeHttpMethods();
                options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
                // Бюджет должен покрывать все попытки: AttemptTimeout * (MaxRetryAttempts + 1) = 20s,
                // иначе total-таймаут обрывает повторы, и они почти не отрабатывают.
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(20);
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
            });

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