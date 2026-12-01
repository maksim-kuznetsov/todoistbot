namespace TodoistBot.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Authorization;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;
using TodoistBot.Infrastructure.Persistence;
using WireMock.Server;

/// <summary>Общая инфраструктура интеграционных тестов: PostgreSQL, WireMock, тестовый хост.</summary>
public abstract class IntegrationTestBase : IAsyncLifetime
{
    private string _keysPath = string.Empty;

    protected PostgreSqlContainer Postgres { get; private set; } = null!;

    protected WireMockServer WireMock { get; private set; } = null!;

    protected WebApplicationFactory<Program> Factory { get; private set; } = null!;

    protected HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();

        await Postgres.StartAsync();

        WireMock = WireMockServer.Start();
        _keysPath = Path.Combine(Path.GetTempPath(), "todobot-tests-" + Guid.NewGuid().ToString("N"));

        Factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.ConfigureAppConfiguration((_, configuration) =>
                {
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["TelegramBot:Token"] = "0000000000:test-token",
                        ["TelegramBot:PollingEnabled"] = "false",
                        ["Database:Provider"] = "Postgres",
                        ["Database:ConnectionString"] = Postgres.GetConnectionString(),
                        ["Todoist:ClientId"] = "test-client",
                        ["Todoist:ClientSecret"] = "test-secret",
                        ["Todoist:RedirectUri"] = "http://localhost/todoist/oauth/callback",
                        ["Todoist:AuthorizationUrl"] = $"{WireMock.Url}/oauth/authorize",
                        ["Todoist:TokenUrl"] = $"{WireMock.Url}/oauth/access_token",
                        ["Todoist:ApiBaseUrl"] = WireMock.Url,
                        ["Todoist:RevokeUrl"] = $"{WireMock.Url}/api/v1/revoke",
                        ["DataProtection:KeysPath"] = _keysPath,
                    });
                });
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<ITelegramMessageSender>();
                    services.AddSingleton<ITelegramMessageSender, RecordingTelegramMessageSender>();
                });
            });

        Client = Factory.CreateClient();

        await using var scope = Factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        WireMock.Dispose();
        await Postgres.DisposeAsync();

        if (Directory.Exists(_keysPath))
        {
            Directory.Delete(_keysPath, recursive: true);
        }
    }

    protected AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(Postgres.GetConnectionString())
            .Options;

        return new AppDbContext(options);
    }

    protected async Task<User> SeedUserAsync(long telegramUserId, string? firstName = "Тест")
    {
        await using var dbContext = CreateDbContext();
        var user = new User
        {
            TelegramUserId = telegramUserId,
            FirstName = firstName,
            Username = "tester",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            State = DialogState.None,
        };

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();
        return user;
    }

    protected async Task<TodoistBinding> SeedBindingAsync(
        User user,
        string accessToken = "test-access-token",
        string refreshToken = "test-refresh-token",
        DateTimeOffset? accessExpiresAtUtc = null,
        TodoistBindingStatus status = TodoistBindingStatus.Active)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<ITodoistTokenProtector>();

        await using var dbContext = CreateDbContext();
        var binding = new TodoistBinding
        {
            UserId = user.Id,
            TodoistUserId = "todoist-user-1",
            DisplayName = "Тестовый аккаунт",
            AccessTokenProtected = protector.ProtectAccess(accessToken),
            RefreshTokenProtected = protector.ProtectRefresh(refreshToken),
            AccessTokenExpiresAtUtc = accessExpiresAtUtc ?? DateTimeOffset.UtcNow.AddHours(1),
            GrantedScopes = "data:read_write",
            LinkedAtUtc = DateTimeOffset.UtcNow,
            LastValidatedAtUtc = DateTimeOffset.UtcNow,
            Status = status,
            Version = 1,
        };

        dbContext.TodoistBindings.Add(binding);
        await dbContext.SaveChangesAsync();
        return binding;
    }

    protected async Task SeedAuthorizationRequestAsync(
        User user,
        string state,
        DateTimeOffset? expiresAtUtc = null)
    {
        await using var dbContext = CreateDbContext();
        dbContext.TodoistAuthorizationRequests.Add(new TodoistAuthorizationRequest
        {
            UserId = user.Id,
            StateHash = SecureToken.Hash(state),
            CreatedAtUtc = DateTimeOffset.UtcNow,
            ExpiresAtUtc = expiresAtUtc ?? DateTimeOffset.UtcNow.AddMinutes(10),
        });

        await dbContext.SaveChangesAsync();
    }
}