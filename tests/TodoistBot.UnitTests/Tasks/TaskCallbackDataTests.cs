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

    [Fact]
    public void ReopenCallback_RoundTripsTaskId_AndIsNotParsedAsDone()
    {
        var data = TaskCallbackData.BuildReopen("6XGgmFVcrG5RRjVr");

        data.Length.Should().BeLessThanOrEqualTo(64);
        TaskCallbackData.TryParseReopen(data, out var taskId).Should().BeTrue();
        taskId.Should().Be("6XGgmFVcrG5RRjVr");
        TaskCallbackData.TryParseDone(data, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("td:tasks:reopen:")]
    [InlineData("td:tasks:reopen:bad task")]
    [InlineData("td:tasks:reopen:bad:task")]
    [InlineData("td:tasks:reopen:bad/secret")]
    [InlineData("td:tasks:reopen:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void InvalidReopenCallbacks_AreRejected(string data)
    {
        TaskCallbackData.TryParseReopen(data, out _).Should().BeFalse();
    }

    [Fact]
    public void BuildReopen_RejectsInvalidTaskId()
    {
        var action = () => TaskCallbackData.BuildReopen("bad id");

        action.Should().Throw<ArgumentException>();
    }

    // ===== Фича 009: навигация по страницам и обновление =====

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(42)]
    public void PageCallback_RoundTripsIndex_AndIsRecognized(int pageIndex)
    {
        var data = TaskCallbackData.BuildPage(pageIndex);

        data.Length.Should().BeLessThanOrEqualTo(64);
        data.Should().StartWith("td:tasks:page:");
        TaskCallbackData.IsPage(data).Should().BeTrue();
        TaskCallbackData.TryParsePage(data, out var parsed).Should().BeTrue();
        parsed.Should().Be(pageIndex);
    }

    [Fact]
    public void BuildPage_RejectsNegativeIndex()
    {
        var action = () => TaskCallbackData.BuildPage(-1);

        action.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("td:tasks:page:")]
    [InlineData("td:tasks:page:-1")]
    [InlineData("td:tasks:page:x")]
    [InlineData("td:tasks:page:1x")]
    [InlineData("td:tasks:more")]
    [InlineData("")]
    public void InvalidPageCallbacks_AreRejected(string data)
    {
        TaskCallbackData.IsPage(data).Should().BeFalse();
        TaskCallbackData.TryParsePage(data, out _).Should().BeFalse();
    }

    [Fact]
    public void RefreshCallback_IsRecognized()
    {
        TaskCallbackData.Refresh.Should().Be("td:tasks:refresh");
        TaskCallbackData.Refresh.Length.Should().BeLessThanOrEqualTo(64);
        TaskCallbackData.IsRefresh(TaskCallbackData.Refresh).Should().BeTrue();
        TaskCallbackData.IsRefresh(TaskCallbackData.More).Should().BeFalse();
        TaskCallbackData.IsRefresh(TaskCallbackData.BuildPage(1)).Should().BeFalse();
    }

    [Fact]
    public void PageAndRefreshCallbacks_AreTaskCallbacks()
    {
        TaskCallbackData.IsTaskCallback(TaskCallbackData.BuildPage(3)).Should().BeTrue();
        TaskCallbackData.IsTaskCallback(TaskCallbackData.Refresh).Should().BeTrue();
    }

    // ===== Фича 011: кнопка добавления задачи из списка =====

    [Fact]
    public void AddCallback_IsRecognized()
    {
        TaskCallbackData.Add.Should().Be("td:tasks:add");
        TaskCallbackData.Add.Length.Should().BeLessThanOrEqualTo(64);
        TaskCallbackData.IsAdd(TaskCallbackData.Add).Should().BeTrue();
        TaskCallbackData.IsTaskCallback(TaskCallbackData.Add).Should().BeTrue();
    }

    [Fact]
    public void AddCallback_DoesNotCollideWithOtherCallbacks()
    {
        TaskCallbackData.IsAdd(TaskCallbackData.Refresh).Should().BeFalse();
        TaskCallbackData.IsAdd(TaskCallbackData.More).Should().BeFalse();
        TaskCallbackData.IsAdd(TaskCallbackData.BuildPage(1)).Should().BeFalse();
        TaskCallbackData.IsAdd(TaskCallbackData.BuildDone("task-1")).Should().BeFalse();
        TaskCallbackData.IsAdd(TaskCallbackData.BuildReopen("task-1")).Should().BeFalse();
        TaskCallbackData.IsRefresh(TaskCallbackData.Add).Should().BeFalse();
    }
}
