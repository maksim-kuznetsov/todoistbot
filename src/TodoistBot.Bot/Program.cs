using Microsoft.Extensions.Options;
using Serilog;
using Telegram.Bot;
using TodoistBot.Application;
using TodoistBot.Application.Abstractions;
using TodoistBot.Bot.Configuration;
using TodoistBot.Bot.Logging;
using TodoistBot.Bot.Messaging;
using TodoistBot.Bot.Polling;
using TodoistBot.Infrastructure;
using TodoistBot.Infrastructure.Configuration;

var builder = WebApplication.CreateBuilder(args);

// Структурированное логирование Serilog с маскировкой чувствительных данных (FR-009, принцип V).
builder.Host.UseSerilog((_, _, loggerConfiguration) => loggerConfiguration
    .MinimumLevel.Information()
    .Enrich.FromLogContext()
    .Destructure.With<SensitiveDataDestructuringPolicy>()
    .WriteTo.Console()
    .WriteTo.File("logs/todobot-.log", rollingInterval: RollingInterval.Day));

// Конфигурация через Options Pattern (User Secrets / переменные окружения).
builder.Services.Configure<TelegramBotOptions>(builder.Configuration.GetSection(TelegramBotOptions.SectionName));
builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddApplication();

builder.Services.AddSingleton<ITelegramMessageSender, TelegramMessageSender>();
builder.Services.AddSingleton<ITelegramBotClient>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<TelegramBotOptions>>().Value;

    if (string.IsNullOrWhiteSpace(options.Token))
    {
        throw new InvalidOperationException(
            "Не задан токен бота. Укажите TelegramBot:Token через user-secrets "
            + "или переменную окружения TelegramBot__Token.");
    }

    return new TelegramBotClient(options.Token);
});

builder.Services.AddHostedService<LongPollingService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    await app.Services.ApplyMigrationsAsync();
}

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

/// <summary>Маркер для интеграционного тестирования (WebApplicationFactory).</summary>
public partial class Program;
