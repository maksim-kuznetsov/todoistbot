using System.Globalization;

namespace TodoistBot.Domain.ValueObjects;

/// <summary>
/// Идентификатор пользователя в Telegram. Ключ мультитенантности: все прикладные
/// операции ограничены этим значением (принцип II конституции).
/// </summary>
public readonly record struct TelegramUserId
{
    private TelegramUserId(long value) => Value = value;

    /// <summary>Числовой идентификатор Telegram (положительный).</summary>
    public long Value { get; }

    /// <summary>Создать идентификатор; отклоняет неположительные значения.</summary>
    public static TelegramUserId From(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        return new(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
