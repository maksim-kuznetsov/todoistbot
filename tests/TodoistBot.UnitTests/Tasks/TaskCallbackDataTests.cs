namespace TodoistBot.UnitTests.Tasks;

using FluentAssertions;
using TodoistBot.Application.Todoist.Tasks.Common;

public sealed class TaskCallbackDataTests
{
    [Fact]
    public void MoreCallback_IsRecognized()
    {
        TaskCallbackData.IsMore(TaskCallbackData.More).Should().BeTrue();
        TaskCallbackData.IsTaskCallback(TaskCallbackData.More).Should().BeTrue();
    }

    [Fact]
    public void DoneCallback_RoundTripsTaskId()
    {
        var data = TaskCallbackData.BuildDone("6XGgmFVcrG5RRjVr");

        data.Length.Should().BeLessThanOrEqualTo(64);
        TaskCallbackData.TryParseDone(data, out var taskId).Should().BeTrue();
        taskId.Should().Be("6XGgmFVcrG5RRjVr");
    }

    [Fact]
    public void DoneCallback_AcceptsMaximumTaskIdLength()
    {
        var taskId = new string('a', 40);
        var data = TaskCallbackData.BuildDone(taskId);

        data.Length.Should().Be(54);
        TaskCallbackData.TryParseDone(data, out var parsed).Should().BeTrue();
        parsed.Should().Be(taskId);
    }

    [Theory]
    [InlineData("td:tasks:done:")]
    [InlineData("td:tasks:done:bad task")]
    [InlineData("td:tasks:done:bad:task")]
    [InlineData("td:tasks:done:bad/secret")]
    [InlineData("td:tasks:done:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void InvalidDoneCallbacks_AreRejected(string data)
    {
        TaskCallbackData.TryParseDone(data, out _).Should().BeFalse();
    }

    [Fact]
    public void BuildDone_RejectsInvalidTaskId()
    {
        var action = () => TaskCallbackData.BuildDone("bad id");

        action.Should().Throw<ArgumentException>();
    }
}
