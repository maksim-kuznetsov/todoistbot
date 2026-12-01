namespace TodoistBot.IntegrationTests.Infrastructure;

using System.Collections.Concurrent;
using System.Text;
using TodoistBot.Application.Abstractions;
using TodoistBot.Domain.Results;
using TodoistBot.Domain.ValueObjects;

/// <summary>Тестовый отправитель сообщений: запоминает тексты, клавиатуры, насыщенные сообщения и редактирования.</summary>
public sealed class RecordingTelegramMessageSender : ITelegramMessageSender
{
    private readonly ConcurrentQueue<(TelegramUserId UserId, string Text)> _messages = new();
    private readonly ConcurrentQueue<SentKeyboardMessage> _keyboardMessages = new();
    private readonly ConcurrentQueue<EditedMessage> _edits = new();
    private readonly ConcurrentQueue<SentRichMessage> _richMessages = new();
    private readonly ConcurrentQueue<EditedRichMessage> _richEdits = new();
    private readonly ConcurrentQueue<(string CallbackId, string Text)> _answers = new();
    private readonly ConcurrentQueue<(TelegramUserId UserId, int MessageId)> _deletedMessages = new();
    private int _nextMessageId;

    public IReadOnlyCollection<(TelegramUserId UserId, string Text)> Messages => _messages.ToArray();

    public IReadOnlyCollection<SentKeyboardMessage> KeyboardMessages => _keyboardMessages.ToArray();

    public IReadOnlyCollection<EditedMessage> Edits => _edits.ToArray();

    public IReadOnlyCollection<SentRichMessage> RichMessages => _richMessages.ToArray();

    public IReadOnlyCollection<EditedRichMessage> RichEdits => _richEdits.ToArray();

    public IReadOnlyCollection<(string CallbackId, string Text)> Answers => _answers.ToArray();

    public IReadOnlyCollection<(TelegramUserId UserId, int MessageId)> DeletedMessages => _deletedMessages.ToArray();

    public bool FailEdits { get; set; }

    public bool FailDeletes { get; set; }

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
        _keyboardMessages.Enqueue(new SentKeyboardMessage(
            telegramUserId,
            NextMessageId(),
            text,
            [buttons]));
        return Task.CompletedTask;
    }

    public Task<TelegramSentMessage> SendTextWithKeyboardAsync(
        TelegramUserId telegramUserId,
        string text,
        IReadOnlyList<IReadOnlyList<TelegramButton>> buttonRows,
        CancellationToken cancellationToken)
    {
        var messageId = NextMessageId();
        _messages.Enqueue((telegramUserId, text));
        _keyboardMessages.Enqueue(new SentKeyboardMessage(telegramUserId, messageId, text, buttonRows));
        return Task.FromResult(new TelegramSentMessage(messageId));
    }

    public Task<Result> TryEditTextWithKeyboardAsync(
        TelegramUserId telegramUserId,
        int messageId,
        string text,
        IReadOnlyList<IReadOnlyList<TelegramButton>> buttonRows,
        CancellationToken cancellationToken)
    {
        _edits.Enqueue(new EditedMessage(telegramUserId, messageId, text, buttonRows));
        return Task.FromResult(FailEdits
            ? Result.Failure(new Error("telegram.edit_failed", "Не удалось обновить сообщение."))
            : Result.Success());
    }

    public Task<TelegramSentMessage> SendRichMessageAsync(
        TelegramUserId telegramUserId,
        TelegramRichMessage message,
        TelegramRichFallback fallback,
        CancellationToken cancellationToken)
    {
        var messageId = NextMessageId();
        _richMessages.Enqueue(new SentRichMessage(telegramUserId, messageId, message, fallback));
        return Task.FromResult(new TelegramSentMessage(messageId));
    }

    public Task<Result> TryEditRichMessageAsync(
        TelegramUserId telegramUserId,
        int messageId,
        TelegramRichMessage message,
        TelegramRichFallback fallback,
        CancellationToken cancellationToken)
    {
        _richEdits.Enqueue(new EditedRichMessage(telegramUserId, messageId, message, fallback));
        return Task.FromResult(FailEdits
            ? Result.Failure(new Error("telegram.edit_failed", "Не удалось обновить сообщение."))
            : Result.Success());
    }

    public Task<Result> TryDeleteMessageAsync(
        TelegramUserId telegramUserId,
        int messageId,
        CancellationToken cancellationToken)
    {
        if (FailDeletes)
        {
            return Task.FromResult(Result.Failure(new Error("telegram.delete_failed", "Не удалось удалить сообщение.")));
        }

        _deletedMessages.Enqueue((telegramUserId, messageId));
        return Task.FromResult(Result.Success());
    }

    public Task AnswerCallbackAsync(string callbackId, string text, CancellationToken cancellationToken)
    {
        _answers.Enqueue((callbackId, text));
        return Task.CompletedTask;
    }

    private int NextMessageId() => Interlocked.Increment(ref _nextMessageId);
}

public sealed record SentKeyboardMessage(
    TelegramUserId UserId,
    int MessageId,
    string Text,
    IReadOnlyList<IReadOnlyList<TelegramButton>> ButtonRows);

public sealed record EditedMessage(
    TelegramUserId UserId,
    int MessageId,
    string Text,
    IReadOnlyList<IReadOnlyList<TelegramButton>> ButtonRows);

public sealed record SentRichMessage(
    TelegramUserId UserId,
    int MessageId,
    TelegramRichMessage Message,
    TelegramRichFallback Fallback)
{
    public string Text => RichMessageText.Flatten(Message);

    public IReadOnlyList<IReadOnlyList<TelegramButton>> ButtonRows => Fallback.ButtonRows;
}

public sealed record EditedRichMessage(
    TelegramUserId UserId,
    int MessageId,
    TelegramRichMessage Message,
    TelegramRichFallback Fallback)
{
    public string Text => RichMessageText.Flatten(Message);

    public IReadOnlyList<IReadOnlyList<TelegramButton>> ButtonRows => Fallback.ButtonRows;
}

internal static class RichMessageText
{
    public static string Flatten(TelegramRichMessage message)
    {
        var builder = new StringBuilder();
        foreach (var paragraph in message.Paragraphs)
        {
            foreach (var inline in paragraph.Inlines)
            {
                switch (inline)
                {
                    case TelegramRichText text:
                        builder.Append(text.Text);
                        break;
                    case TelegramRichBold bold:
                        builder.Append(bold.Text);
                        break;
                    case TelegramRichMuted muted:
                        builder.Append(muted.Text);
                        break;
                }
            }

            builder.Append('\n');
        }

        return builder.ToString();
    }
}
