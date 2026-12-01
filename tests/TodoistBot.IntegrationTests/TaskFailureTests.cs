namespace TodoistBot.IntegrationTests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TodoistBot.Domain.Enums;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

public sealed class TaskFailureTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task Tasks_UnauthorizedWithFailedRefresh_InvalidatesBindingAndOffersRelink()
    {
        var user = await SeedUserAsync(9401);
        await SeedBindingAsync(user);
        ConfigureTasksStatus(401);
        ConfigureProjects();
        WireMock
            .Given(Request.Create().WithPath("/oauth/access_token").UsingPost())
            .RespondWith(Response.Create().WithStatusCode(400));

        await RouteMessageAsync(9401, "/tasks");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9401 && message.Text.Contains("/link"));
        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.Status.Should().Be(TodoistBindingStatus.Invalid);
    }

    [IntegrationFact]
    public async Task Tasks_Forbidden_ReportsInsufficientRights()
    {
        var user = await SeedUserAsync(9402);
        await SeedBindingAsync(user);
        ConfigureTasksStatus(403);
        ConfigureProjects();

        await RouteMessageAsync(9402, "/tasks");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9402 && message.Text.Contains("не хватает прав"));
        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.Status.Should().Be(TodoistBindingStatus.Active);
    }

    [IntegrationFact]
    public async Task Tasks_ServerError_ReportsListUnavailable()
    {
        var user = await SeedUserAsync(9403);
        await SeedBindingAsync(user);
        ConfigureTasksStatus(500);
        ConfigureProjects();

        await RouteMessageAsync(9403, "/tasks");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9403 && message.Text.Contains("Не удалось загрузить задачи"));
        await using var dbContext = CreateDbContext();
        var binding = await dbContext.TodoistBindings.SingleAsync(item => item.UserId == user.Id);
        binding.Status.Should().Be(TodoistBindingStatus.Active);
    }

    [IntegrationFact]
    public async Task Tasks_Timeout_ReportsListUnavailableWithoutHanging()
    {
        var user = await SeedUserAsync(9404);
        await SeedBindingAsync(user);
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithDelay(TimeSpan.FromSeconds(3)));
        ConfigureProjects();

        await RouteMessageAsync(9404, "/tasks");

        Sender.Messages.Should().Contain(message =>
            message.UserId.Value == 9404 && message.Text.Contains("Не удалось загрузить задачи"));
        await Task.Delay(TimeSpan.FromSeconds(2));
        WireMock.LogEntries.Count(entry => entry.RequestMessage?.Path == "/api/v1/tasks").Should().Be(1);
    }

    private void ConfigureTasksStatus(int statusCode)
    {
        WireMock
            .Given(Request.Create().WithPath("/api/v1/tasks").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(statusCode));
    }

    private void ConfigureProjects()
    {
        WireMock
            .Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create()
                .WithStatusCode(200)
                .WithBodyAsJson(new Dictionary<string, object>
                {
                    ["results"] = Array.Empty<object>(),
                    ["next_cursor"] = null!,
                }));
    }
}
