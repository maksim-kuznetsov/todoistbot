namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using TodoistBot.Application.Abstractions;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TaskCompletionTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Complete_ClosesTaskOnceAndUpdatesMessage()
    {
        var user = await SeedUserAsync(9301);
        await SeedBindingAsync(user);
        ConfigureTasks();
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks/task-1/close").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(204));

        await RouteMessageAsync(9301, "/tasks");
        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9301);
        var complete = message.ButtonRows.SelectMany(row => row).Single(button => button.Text == "⬜ Задача 01");

        await RouteCallbackAsync(9301, complete.CallbackData, message.MessageId);

        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks/task-1/close").Should().Be(1);
        Sender.RichEdits.Last(item => item.UserId.Value == 9301).Text.Should().Contain("Задача 01");
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("Задача выполнена"));

        await RouteCallbackAsync(9301, complete.CallbackData, message.MessageId);

        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks/task-1/close").Should().Be(1);
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("уже выполнена"));
    }

    [IntegrationFact]
    public async Task Reopen_ReturnsTaskToActive()
    {
        var user = await SeedUserAsync(9304);
        await SeedBindingAsync(user);
        ConfigureTasks();
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks/task-1/close").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(204));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks/task-1/reopen").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(204));

        await RouteMessageAsync(9304, "/tasks");
        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9304);
        var complete = message.ButtonRows.SelectMany(row => row).Single(button => button.Text == "⬜ Задача 01");
        await RouteCallbackAsync(9304, complete.CallbackData, message.MessageId);

        var edit = Sender.RichEdits.Last(item => item.UserId.Value == 9304);
        var reopen = edit.Message.Paragraphs
            .SelectMany(paragraph => paragraph.Inlines)
            .OfType<TelegramRichAction>()
            .Single(action => action.Label == "☑️");

        await RouteCallbackAsync(9304, reopen.CallbackData, message.MessageId);

        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks/task-1/reopen").Should().Be(1);
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("возвращена"));
    }

    [IntegrationFact]
    public async Task Complete_WhenTodoistReturns404_MarksTaskCompleted()
    {
        var user = await SeedUserAsync(9302);
        await SeedBindingAsync(user);
        ConfigureTasks();
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks/task-1/close").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(404));

        await RouteMessageAsync(9302, "/tasks");
        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9302);
        var complete = message.ButtonRows.SelectMany(row => row).Single(button => button.Text == "⬜ Задача 01");

        await RouteCallbackAsync(9302, complete.CallbackData, message.MessageId);

        Sender.RichEdits.Last(item => item.UserId.Value == 9302).Text.Should().Contain("Задача 01");
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("уже выполнена или удалена"));
    }

    [IntegrationFact]
    public async Task Complete_WithForeignTaskId_DoesNotCallTodoist()
    {
        var user = await SeedUserAsync(9303);
        await SeedBindingAsync(user);
        ConfigureTasks();

        await RouteMessageAsync(9303, "/tasks");
        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9303);

        await RouteCallbackAsync(9303, "td:tasks:done:foreign-task", message.MessageId);

        WireMock.LogEntries
            .Where(entry => entry.RequestMessage != null
                && entry.RequestMessage.Path == "/api/v1/tasks/foreign-task/close")
            .Should().BeEmpty();
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("не найдена в этом списке"));
    }

    [IntegrationFact]
    public async Task Complete_NestedSubtask_ClosesOnlyThatTask()
    {
        var user = await SeedUserAsync(9305);
        await SeedBindingAsync(user);
        ConfigureNestedTasks();
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks/child/close").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(204));

        await RouteMessageAsync(9305, "/tasks");
        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9305);
        var complete = message.ButtonRows.SelectMany(row => row).Single(button => button.Text == "⬜ Подзадача");

        await RouteCallbackAsync(9305, complete.CallbackData, message.MessageId);

        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks/child/close").Should().Be(1);
        WireMock.LogEntries
            .Where(entry => entry.RequestMessage?.Path == "/api/v1/tasks/parent/close")
            .Should().BeEmpty();
        Sender.RichEdits.Last(item => item.UserId.Value == 9305).Text.Should().Contain("Подзадача");
    }

    [IntegrationFact]
    public async Task Complete_ParentWithActiveChildren_KeepsChildrenVisible()
    {
        var user = await SeedUserAsync(9306);
        await SeedBindingAsync(user);
        ConfigureNestedTasks();
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks/parent/close").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(204));

        await RouteMessageAsync(9306, "/tasks");
        var message = Sender.RichMessages.Last(item => item.UserId.Value == 9306);
        var complete = message.ButtonRows.SelectMany(row => row).Single(button => button.Text == "⬜ Родитель");

        await RouteCallbackAsync(9306, complete.CallbackData, message.MessageId);

        Sender.RichEdits.Last(item => item.UserId.Value == 9306).Text
            .Should().Contain("Родитель").And.Contain("Подзадача");
    }

    private void ConfigureNestedTasks()
    {
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["id"] = "parent",
                            ["content"] = "Родитель",
                            ["project_id"] = "inbox",
                            ["priority"] = 1,
                            ["checked"] = false,
                            ["is_deleted"] = false,
                            ["parent_id"] = null,
                            ["due"] = null,
                        },
                        new Dictionary<string, object?>
                        {
                            ["id"] = "child",
                            ["content"] = "Подзадача",
                            ["project_id"] = "inbox",
                            ["priority"] = 1,
                            ["checked"] = false,
                            ["is_deleted"] = false,
                            ["parent_id"] = "parent",
                            ["due"] = null,
                        },
                    },
                    ["next_cursor"] = null!,
                }));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object>
                        {
                            ["id"] = "inbox",
                            ["name"] = "Inbox",
                            ["inbox_project"] = true,
                        },
                    },
                    ["next_cursor"] = null!,
                }));
    }

    private void ConfigureTasks()
    {
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["id"] = "task-1",
                            ["content"] = "Задача 01",
                            ["project_id"] = "inbox",
                            ["priority"] = 1,
                            ["checked"] = false,
                            ["is_deleted"] = false,
                            ["due"] = null,
                        },
                    },
                    ["next_cursor"] = null!,
                }));
        WireMock
            .Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = new[]
                    {
                        new Dictionary<string, object>
                        {
                            ["id"] = "inbox",
                            ["name"] = "Inbox",
                            ["inbox_project"] = true,
                        },
                    },
                    ["next_cursor"] = null!,
                }));
    }
}
