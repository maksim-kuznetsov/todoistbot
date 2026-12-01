namespace TodoistBot.Application.Abstractions;

/// <summary>
/// Транспортно-независимое представление насыщенного сообщения (без типов Telegram и HTML).
/// Позволяет слою Application формировать интерактивное содержимое, не зная о транспорте.
/// </summary>
public sealed record TelegramRichMessage(
    IReadOnlyList<TelegramRichParagraph> Paragraphs,
    IReadOnlyList<TelegramRichButtonRow> ButtonRows);

/// <summary>Параграф сообщения — последовательность инлайн-элементов.</summary>
public sealed record TelegramRichParagraph(IReadOnlyList<ITelegramRichInline> Inlines);

/// <summary>Инлайн-элемент параграфа.</summary>
public interface ITelegramRichInline
{
}

/// <summary>Обычный текст (экранируется при рендере; переводы строк сохраняются как переносы).</summary>
public sealed record TelegramRichText(string Text) : ITelegramRichInline;

/// <summary>Полужирный текст (экранируется при рендере; используется для важных задач).</summary>
public sealed record TelegramRichBold(string Text) : ITelegramRichInline;

/// <summary>
/// Второстепенный (приглушённый) текст (экранируется при рендере; используется для срока задачи,
/// который не должен сливаться с названием). Отображение (например, курсив) задаёт Bot-слой.
/// </summary>
public sealed record TelegramRichMuted(string Text) : ITelegramRichInline;

/// <summary>Инлайн-кнопка действия внутри параграфа.</summary>
public sealed record TelegramRichAction(
    string Label,
    string CallbackData,
    TelegramButtonStyle Style = TelegramButtonStyle.Default) : ITelegramRichInline;

/// <summary>Блок-строка кнопок.</summary>
public sealed record TelegramRichButtonRow(IReadOnlyList<TelegramRichButton> Buttons);

/// <summary>Кнопка в строке действий.</summary>
public sealed record TelegramRichButton(
    string Label,
    string CallbackData,
    TelegramButtonStyle Style = TelegramButtonStyle.Default);

/// <summary>Представление на случай, если клиент не поддерживает насыщенные сообщения.</summary>
public sealed record TelegramRichFallback(
    string Text,
    IReadOnlyList<IReadOnlyList<TelegramButton>> ButtonRows);
