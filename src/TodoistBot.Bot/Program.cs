using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Serilog;
using Telegram.Bot;
using TodoistBot.Application;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Configuration;
using TodoistBot.Bot.Configuration;
using TodoistBot.Bot.Endpoints;
using TodoistBot.Bot.Logging;
using TodoistBot.Bot.Messaging;
using TodoistBot.Bot.Polling;
using TodoistBot.Infrastructure;
using TodoistBot.Infrastructure.Configuration;
using AppDataProtectionOptions = TodoistBot.Infrastructure.Configuration.DataProtectionOptions;

var builder = WebApplication.CreateBuilder(args);

// Путь к логам строим от ContentRootPath, а не от текущего рабочего каталога процесса:
// при запуске из другого каталога (docker, systemd, dotnet run из корня solution)
// файлы должны попадать в каталог приложения.
var logsPath = Path.Combine(builder.Environment.ContentRootPath, "logs", "todobot-.log");

// Структурированное логирование Serilog с маскировкой чувствительных данных (FR-009, принцип V).
builder.Host.UseSerilog((_, _, loggerConfiguration) => loggerConfiguration
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore.Hosting.Diagnostics", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Destructure.With<SensitiveDataDestructuringPolicy>()
    .WriteTo.Console()
    .WriteTo.File(logsPath, rollingInterval: RollingInterval.Day));

// Не логировать query string OAuth callback (code/state) стандартными логами ASP.NET Core.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

// Конфигурация через Options Pattern (User Secrets / переменные окружения).
builder.Services.Configure<TelegramBotOptions>(builder.Configuration.GetSection(TelegramBotOptions.SectionName));
builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));
builder.Services.Configure<AppDataProtectionOptions>(builder.Configuration.GetSection(AppDataProtectionOptions.SectionName));

// Токен бота валидируем на старте (как TaskManagementOptions/TodoistOptions), а не лениво
// в фабрике: иначе при PollingEnabled=false конфигурация осталась бы непроверенной.
builder.Services.AddOptions<TelegramBotOptions>()
    .Bind(builder.Configuration.GetSection(TelegramBotOptions.SectionName))
    .Validate(options => !string.IsNullOrWhiteSpace(options.Token), "Не задан TelegramBot:Token.")
    .ValidateOnStart();

builder.Services.AddOptions<TaskManagementOptions>()
    .Bind(builder.Configuration.GetSection(TaskManagementOptions.SectionName))
    .Validate(options => options.PageSize is >= 1 and <= 50, "Tasks:PageSize должен быть от 1 до 50.")
    .Validate(
        options => options.ViewLifetimeMinutes is >= 1 and <= 1440,
        "Tasks:ViewLifetimeMinutes должен быть от 1 до 1440.")
    .Validate(
        options => options.MaxContentLength is >= 1 and <= 4096,
        "Tasks:MaxContentLength должен быть от 1 до 4096.")
    .Validate(
        options => options.MaxTitleLength is >= 10 and <= 500,
        "Tasks:MaxTitleLength должен быть от 10 до 500.")
    .Validate(
        options => options.OverallTimeoutSeconds is >= 1 and <= 120,
        "Tasks:OverallTimeoutSeconds должен быть от 1 до 120.")
    .ValidateOnStart();

builder.Services.AddOptions<TodoistOptions>()
    .Bind(builder.Configuration.GetSection(TodoistOptions.SectionName))
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.ClientId),
        "Не задан Todoist:ClientId.")
    .Validate(
        options => !string.IsNullOrWhiteSpace(options.ClientSecret),
        "Не задан Todoist:ClientSecret.")
    .Validate(
        options => Uri.TryCreate(options.RedirectUri, UriKind.Absolute, out _),
        "Todoist:RedirectUri должен быть абсолютным URL.")
    .Validate(
        options => options.PendingLinkLifetimeMinutes > 0,
        "Todoist:PendingLinkLifetimeMinutes должен быть положительным.")
    .Validate(
        options => options.UnlinkConfirmationLifetimeMinutes > 0,
        "Todoist:UnlinkConfirmationLifetimeMinutes должен быть положительным.")
    .ValidateOnStart();

var dataProtectionOptions = builder.Configuration
    .GetSection(AppDataProtectionOptions.SectionName)
    .Get<AppDataProtectionOptions>() ?? new AppDataProtectionOptions();

var keysPath = Path.IsPathRooted(dataProtectionOptions.KeysPath)
    ? dataProtectionOptions.KeysPath
    : Path.Combine(builder.Environment.ContentRootPath, dataProtectionOptions.KeysPath);

Directory.CreateDirectory(keysPath);

builder.Services
    .AddDataProtection()
    .SetApplicationName("TodoistBot")
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();

builder.Services.AddSingleton<ITelegramMessageSender, TelegramMessageSender>();
builder.Services.AddSingleton<ITelegramBotClient>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<TelegramBotOptions>>().Value;
    return new TelegramBotClient(options.Token);
});

if (builder.Configuration.GetValue("TelegramBot:PollingEnabled", true))
{
    builder.Services.AddHostedService<LongPollingService>();
}

var app = builder.Build();

var applyMigrations = builder.Configuration.GetValue(
    "Database:ApplyMigrationsOnStartup",
    app.Environment.IsDevelopment());

if (applyMigrations)
{
    await app.Services.ApplyMigrationsAsync();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapTodoistOAuthEndpoints();

app.Run();

/// <summary>Маркер для интеграционного тестирования (WebApplicationFactory).</summary>
public partial class Program;
