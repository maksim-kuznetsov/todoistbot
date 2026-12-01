namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Application.Todoist.Tasks.Common;

public sealed class TaskContentValidatorTests
{
    private readonly TaskContentValidator _validator = new(Options.Create(new TaskManagementOptions()));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n\t")]
    public void EmptyText_IsRejected(string text)
    {
        var result = _validator.Validate(text);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TaskErrors.EmptyContent.Code);
    }

    [Fact]
    public void Text_IsTrimmedButInternalWhitespaceIsPreserved()
    {
        var result = _validator.Validate("  Купить  молоко  ");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Купить  молоко");
    }

    [Fact]
    public void SlashText_IsPreservedAsTaskTitle()
    {
        var result = _validator.Validate("/help — это название");

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("/help — это название");
    }

    [Fact]
    public void Exactly500Graphemes_IsAccepted()
    {
        var text = string.Concat(Enumerable.Repeat("😀", 500));

        var result = _validator.Validate(text);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void MoreThan500Graphemes_IsRejectedWithLength()
    {
        var text = string.Concat(Enumerable.Repeat("😀", 501));

        var result = _validator.Validate(text);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TaskErrors.ContentTooLongCode);
        result.Error.Message.Should().Contain("501").And.Contain("500");
    }
}
