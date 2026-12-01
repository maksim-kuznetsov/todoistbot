namespace TodoistBot.Application.Abstractions;

/// <summary>Стиль кнопки насыщенного сообщения (Telegram rich message).</summary>
public enum TelegramButtonStyle
{
    /// <summary>Стиль по умолчанию (без явного цвета).</summary>
    Default,

    /// <summary>Акцентный стиль.</summary>
    Primary,

    /// <summary>Стиль успеха.</summary>
    Success,

    /// <summary>Стиль опасности.</summary>
    Danger,

    /// <summary>Отображается как обычная ссылка без рамки (только для callback-кнопок).</summary>
    Link,
}
