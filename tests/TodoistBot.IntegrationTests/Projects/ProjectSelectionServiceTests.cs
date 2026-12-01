namespace TodoistBot.IntegrationTests.Projects;

using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using TodoistBot.Application.Todoist.Projects;
using TodoistBot.Domain.ValueObjects;
using TodoistBot.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;

/// <summary>`ProjectSelectionService` + WireMock `GET /api/v1/projects`. Principle V/VII. Skipped без Docker.</summary>
public sealed class ProjectSelectionServiceTests : IntegrationTestBase
{
    [IntegrationFact]
    public async Task LoadProjects_WireMock_Paginated_Inbox_PerUser()
    {
        var user = await SeedUserAsync(9401);
        await SeedBindingAsync(user);

        WireMock.Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(200).WithBodyAsJson(new Dictionary<string, object>
            {
                ["results"] = new object[]
                {
                    new Dictionary<string, object> { ["id"] = "inbox", ["name"] = "Inbox", ["inbox_project"] = true },
                    new Dictionary<string, object> { ["id"] = "p1", ["name"] = "Работа", ["inbox_project"] = false },
                },
                ["next_cursor"] = null!,
            }));

        using var scope = Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ProjectSelectionService>();

        var result = await service.LoadProjectsAsync(TelegramUserId.From(user.TelegramUserId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Contain(p => p.IsInbox);
        result.Value.Should().Contain(p => p.Id == "p1" && p.Name == "Работа");
    }

    [IntegrationFact]
    public async Task ProjectListUnavailable_KeepsSelection()
    {
        var user = await SeedUserAsync(9402);
        await SeedBindingAsync(user);
        await using (var db = CreateDbContext())
        {
            var u = await db.Users.FindAsync(user.Id);
            u!.SelectedProjectId = "p1";
            await db.SaveChangesAsync();
        }

        WireMock.Given(Request.Create().WithPath("/api/v1/projects").UsingGet())
            .RespondWith(Response.Create().WithStatusCode(500));

        using var scope = Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ProjectSelectionService>();
        var result = await service.GetSelectionAsync(TelegramUserId.From(user.TelegramUserId), CancellationToken.None);

        result.IsFailure.Should().BeTrue();

        await using var db2 = CreateDbContext();
        var reloaded = await db2.Users.FindAsync(user.Id);
        reloaded!.SelectedProjectId.Should().Be("p1");
    }
}
