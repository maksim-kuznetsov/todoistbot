namespace TodoistBot.IntegrationTests.Infrastructure;

using System.Collections.Concurrent;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.ValueObjects;

/// <summary>Тестовый отправитель сообщений: запоминает тексты, не обращается к Telegram.</summary>
public sealed class RecordingTelegramMessageSender : ITelegramMessageSender
{
    private readonly ConcurrentQueue<(TelegramUserId UserId, string Text)> _messages = new();

    public IReadOnlyCollection<(TelegramUserId UserId, string Text)> Messages => _messages.ToArray();

    public Task SendTextAsync(TelegramUserId telegramUserId, string text, CancellationToken cancellationToken)
    {
        _messages.Enqueue((telegramUserId, text));
        return Task.CompletedTask;
    }

    public Task SendTextWithUrlButtonAsync(
        TelegramUserId telegramUserId,
        string text,
        string buttonText,
        string url,
        CancellationToken cancellationToken)
    {
        _messages.Enqueue((telegramUserId, text));
        return Task.CompletedTask;
    }

    public Task SendTextWithCallbackButtonsAsync(
        TelegramUserId telegramUserId,
        string text,
        IReadOnlyList<TelegramButton> buttons,
        CancellationToken cancellationToken)
    {
        _messages.Enqueue((telegramUserId, text));
        return Task.CompletedTask;
    }

    public Task AnswerCallbackAsync(string callbackId, string text, CancellationToken cancellationToken)
        => Task.CompletedTask;
}