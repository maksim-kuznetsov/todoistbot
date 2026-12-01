namespace TodoistBot.IntegrationTests;

using FluentAssertions;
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
        var message = Sender.KeyboardMessages.Last(item => item.UserId.Value == 9301);
        var complete = message.ButtonRows.SelectMany(row => row).Single(button => button.Text == "Выполнить 1");

        await RouteCallbackAsync(9301, complete.CallbackData, message.MessageId);

        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks/task-1/close").Should().Be(1);
        Sender.Edits.Last(item => item.UserId.Value == 9301).Text.Should().Contain("✅ 1. Задача 01");
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("Задача выполнена"));

        await RouteCallbackAsync(9301, complete.CallbackData, message.MessageId);

        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks/task-1/close").Should().Be(1);
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("уже выполнена"));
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
        var message = Sender.KeyboardMessages.Last(item => item.UserId.Value == 9302);
        var complete = message.ButtonRows.SelectMany(row => row).Single(button => button.Text == "Выполнить 1");

        await RouteCallbackAsync(9302, complete.CallbackData, message.MessageId);

        Sender.Edits.Last(item => item.UserId.Value == 9302).Text.Should().Contain("✅ 1. Задача 01");
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("уже выполнена или удалена"));
    }

    [IntegrationFact]
    public async Task Complete_WithForeignTaskId_DoesNotCallTodoist()
    {
        var user = await SeedUserAsync(9303);
        await SeedBindingAsync(user);
        ConfigureTasks();

        await RouteMessageAsync(9303, "/tasks");
        var message = Sender.KeyboardMessages.Last(item => item.UserId.Value == 9303);

        await RouteCallbackAsync(9303, "td:tasks:done:foreign-task", message.MessageId);

        WireMock.LogEntries
            .Where(entry => entry.RequestMessage != null
                && entry.RequestMessage.Path == "/api/v1/tasks/foreign-task/close")
            .Should().BeEmpty();
        Sender.Answers.Should().Contain(answer => answer.Text.Contains("не найдена в этом списке"));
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
