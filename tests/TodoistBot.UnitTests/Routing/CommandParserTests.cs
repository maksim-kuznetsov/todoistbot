namespace TodoistBot.UnitTests.Routing;

using FluentAssertions;
using TodoistBot.Application.Routing;

public sealed class CommandParserTests
{
    [Theory]
    [InlineData("/add Купить молоко", "Купить молоко")]
    [InlineData("/add@TodoBot   Купить  молоко  ", "Купить  молоко")]
    [InlineData("/add /help", "/help")]
    [InlineData("/add\nКупить молоко", "Купить молоко")]
    public void ExtractArguments_ReturnsTextAfterCommand(string text, string expected)
    {
        CommandParser.ExtractArguments(text).Should().Be(expected);
    }

    [Theory]
    [InlineData("/add")]
    [InlineData("/add   ")]
    [InlineData("/tasks")]
    [InlineData("обычный текст")]
    [InlineData("")]
    [InlineData(null)]
    public void ExtractArguments_ReturnsEmptyWhenNoArguments(string? text)
    {
        CommandParser.ExtractArguments(text).Should().BeEmpty();
    }

    [Fact]
    public void ExtractArguments_PreservesLineBreaksInsideText()
    {
        CommandParser.ExtractArguments("/add Первая строка\nВторая строка")
            .Should().Be("Первая строка\nВторая строка");
    }
}
