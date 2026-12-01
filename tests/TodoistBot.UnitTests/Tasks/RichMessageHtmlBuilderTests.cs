namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using TodoistBot.Application.Abstractions;
using TodoistBot.Bot.Messaging;

public sealed class RichMessageHtmlBuilderTests
{
    [Fact]
    public void BuildHtml_RendersParagraphWithInlineCheckboxAndBoldTitle()
    {
        var message = new TelegramRichMessage(
            [
                new TelegramRichParagraph(
                [
                    new TelegramRichAction("⬜", "td:tasks:done:abc", TelegramButtonStyle.Link),
                    new TelegramRichText(" "),
                    new TelegramRichBold("Купить молоко · Сегодня"),
                ]),
            ],
            []);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().Contain(
            "<p><tg-button type=\"callback_data\" data=\"td:tasks:done:abc\" style=\"link\">⬜</tg-button> <b>Купить молоко · Сегодня</b></p>");
    }

    [Fact]
    public void BuildHtml_EscapesBoldText()
    {
        var message = new TelegramRichMessage(
            [new TelegramRichParagraph([new TelegramRichBold("<b>a&b</b>")])],
            []);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().Contain("<b>&lt;b&gt;a&amp;b&lt;/b&gt;</b>");
    }

    [Fact]
    public void BuildHtml_EscapesUserText()
    {
        var message = new TelegramRichMessage(
            [new TelegramRichParagraph([new TelegramRichText("<b>a&b</b>\nline")])],
            []);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().Contain("&lt;b&gt;a&amp;b&lt;/b&gt;<br>line");
        html.Should().NotContain("<b>");
    }

    [Fact]
    public void BuildHtml_EscapesAttributeQuotes()
    {
        var message = new TelegramRichMessage(
            [],
            [new TelegramRichButtonRow([new TelegramRichButton("Выполнить", "td:done:a\"b")])]);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().Contain("data=\"td:done:a&quot;b\"");
    }

    [Fact]
    public void BuildHtml_DefaultStyle_OmitsStyleAttribute()
    {
        var message = new TelegramRichMessage(
            [],
            [new TelegramRichButtonRow([new TelegramRichButton("Показать ещё", "td:tasks:more")])]);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().Contain(
            "<tg-button-row align=\"center\"><tg-button type=\"callback_data\" data=\"td:tasks:more\">Показать ещё</tg-button></tg-button-row>");
        html.Should().NotContain("style=");
    }

    [Fact]
    public void BuildHtml_DoesNotLeakSecretsOrUrls()
    {
        var message = new TelegramRichMessage(
            [new TelegramRichParagraph([new TelegramRichText("Задача")])],
            [new TelegramRichButtonRow([new TelegramRichButton("✅", "td:tasks:done:task-1", TelegramButtonStyle.Link)])]);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().NotContain("token").And.NotContain("http").And.NotContain("secret");
    }

    // ===== Фича 010: компактный срок =====

    [Fact]
    public void BuildHtml_RendersMutedDueAsSubscript()
    {
        var message = new TelegramRichMessage(
            [
                new TelegramRichParagraph(
                [
                    new TelegramRichBold("Купить молоко"),
                    new TelegramRichText(" · "),
                    new TelegramRichMuted("Сегодня"),
                ]),
            ],
            []);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().Contain("<b>Купить молоко</b> · <sub>Сегодня</sub>");
        html.Should().NotContain("<i>");
    }

    [Fact]
    public void BuildHtml_EscapesMutedText()
    {
        var message = new TelegramRichMessage(
            [new TelegramRichParagraph([new TelegramRichMuted("<b>a&b</b>")])],
            []);

        var html = RichMessageHtmlBuilder.BuildHtml(message);

        html.Should().Contain("<sub>&lt;b&gt;a&amp;b&lt;/b&gt;</sub>");
    }
}
