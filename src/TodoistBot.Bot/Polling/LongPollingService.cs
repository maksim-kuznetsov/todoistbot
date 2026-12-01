namespace TodoistBot.Bot.Polling;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Сервис приёма обновлений в режиме Long Polling (для локальной разработки, FR-011).
/// Транспорт преобразует апдейты Telegram в транспортно-независимые вызовы роутера.
/// </summary>
public sealed class LongPollingService : BackgroundService
{
    private readonly ITelegramBotClient _botClient;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<LongPollingService> _logger;

    public LongPollingService(
        ITelegramBotClient botClient,
        IServiceScopeFactory scopeFactory,
        ILogger<LongPollingService> logger)
    {
        _botClient = botClient;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var botUser = await _botClient.GetMe(stoppingToken).ConfigureAwait(false);
        _logger.LogInformation("Запуск приёма обновлений (Long Polling) для бота @{BotUsername}", botUser.Username);

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = null, // все типы обновлений
        };

        await _botClient
            .ReceiveAsync(HandleUpdateAsync, HandleErrorAsync, receiverOptions, stoppingToken)
            .ConfigureAwait(false);
    }

    private async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        try
        {
            switch (update.Type)
            {
                case UpdateType.Message when update.Message is { } message:
                    await HandleMessageAsync(message, cancellationToken).ConfigureAwait(false);
                    break;

                case UpdateType.CallbackQuery when update.CallbackQuery is { } callbackQuery:
                    await HandleCallbackAsync(callbackQuery, cancellationToken).ConfigureAwait(false);
                    break;

                default:
                    _logger.LogDebug("Пропущен тип обновления {UpdateType}", update.Type);
                    break;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Штатная остановка приложения.
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Необработанная ошибка при обработке обновления");
        }
    }

    private async Task HandleMessageAsync(Message message, CancellationToken cancellationToken)
    {
        if (message.From is not { } from)
        {
            _logger.LogDebug("Сообщение без отправителя — пропущено");
            return;
        }

        var profile = new TelegramUserProfile(TelegramUserId.From(from.Id), from.Username, from.FirstName);

        using var scope = _scopeFactory.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<IBotUpdateRouter>();
        await router
            .RouteMessageAsync(profile, message.Text, message.MessageId, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task HandleCallbackAsync(CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var profile = new TelegramUserProfile(
            TelegramUserId.From(callbackQuery.From.Id),
            callbackQuery.From.Username,
            callbackQuery.From.FirstName);

        using var scope = _scopeFactory.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<IBotUpdateRouter>();
        await router
            .RouteCallbackAsync(
                profile,
                new TelegramCallback(
                    callbackQuery.Id,
                    callbackQuery.Data ?? string.Empty,
                    callbackQuery.Message?.MessageId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private Task HandleErrorAsync(ITelegramBotClient botClient, Exception exception, CancellationToken cancellationToken)
    {
        _logger.LogError(exception, "Ошибка при получении обновлений от Telegram");
        return Task.CompletedTask;
    }
}
