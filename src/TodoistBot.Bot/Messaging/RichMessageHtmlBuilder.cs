namespace TodoistBot.Bot.Messaging;

using System.Text;
using TodoistBot.Application.Abstractions;

/// <summary>
/// Преобразование транспортно-нейтральной модели насыщенного сообщения в Telegram rich-message HTML.
/// Пользовательский текст экранируется; HTML генерируется только из модели.
/// </summary>
public static class RichMessageHtmlBuilder
{
    public static string BuildHtml(TelegramRichMessage message)
    {
        var html = new StringBuilder();

        foreach (var paragraph in message.Paragraphs)
        {
            html.Append("<p>");
            foreach (var inline in paragraph.Inlines)
            {
                switch (inline)
                {
                    case TelegramRichText text:
                        html.Append(EscapeText(text.Text));
                        break;
                    case TelegramRichBold bold:
                        html.Append("<b>").Append(EscapeText(bold.Text)).Append("</b>");
                        break;
                    case TelegramRichMuted muted:
                        // Компактный второстепенный срок (фича 010): <sub> даёт меньший кегль
                        // (rich message не поддерживает цвет/размер шрифта как атрибут).
                        html.Append("<sub>").Append(EscapeText(muted.Text)).Append("</sub>");
                        break;
                    case TelegramRichAction action:
                        AppendButton(html, action.Label, action.CallbackData, action.Style);
                        break;
                }
            }

            html.Append("</p>");
        }

        foreach (var row in message.ButtonRows)
        {
            if (row.Buttons.Count == 0)
            {
                continue;
            }

            html.Append("<tg-button-row align=\"center\">");
            foreach (var button in row.Buttons)
            {
                AppendButton(html, button.Label, button.CallbackData, button.Style);
            }

            html.Append("</tg-button-row>");
        }

        return html.ToString();
    }

    private static void AppendButton(StringBuilder html, string label, string callbackData, TelegramButtonStyle style)
    {
        html.Append("<tg-button type=\"callback_data\" data=\"")
            .Append(EscapeAttribute(callbackData))
            .Append('"');

        if (StyleAttribute(style) is { } styleValue)
        {
            html.Append(" style=\"").Append(styleValue).Append('"');
        }

        html.Append('>').Append(EscapeText(label)).Append("</tg-button>");
    }

    private static string? StyleAttribute(TelegramButtonStyle style) => style switch
    {
        TelegramButtonStyle.Primary => "primary",
        TelegramButtonStyle.Success => "success",
        TelegramButtonStyle.Danger => "danger",
        TelegramButtonStyle.Link => "link",
        _ => null,
    };

    private static string EscapeText(string text)
        => text
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\n", "<br>", StringComparison.Ordinal);

    private static string EscapeAttribute(string text)
        => EscapeText(text).Replace("\"", "&quot;", StringComparison.Ordinal);
}
