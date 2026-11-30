using System.Globalization;

namespace TodoistBot.Domain.ValueObjects;

/// <summary>
/// Идентификатор пользователя в Telegram. Ключ мультитенантности: все прикладные
/// операции ограничены этим значением (принцип II конституции).
/// </summary>
public readonly record struct TelegramUserId(long Value)
{
    public static TelegramUserId From(long value) => new(value);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
