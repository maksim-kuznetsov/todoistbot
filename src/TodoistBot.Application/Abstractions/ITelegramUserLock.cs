namespace TodoistBot.Application.Abstractions;

using TodoistBot.Domain.ValueObjects;

/// <summary>
/// Сериализация обработки по <see cref="TelegramUserId"/>: одновременные действия одного
/// пользователя выполняются последовательно, а разных — параллельно и независимо
/// (принцип III конституции).
/// </summary>
public interface ITelegramUserLock
{
    /// <summary>
    /// Получить блокировку для пользователя. Освобождается при освобождении возвращённого объекта.
    /// </summary>
    Task<IAsyncDisposable> AcquireAsync(TelegramUserId telegramUserId, CancellationToken cancellationToken);
}
