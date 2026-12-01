namespace TodoistBot.UnitTests.Projects;

using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TodoistBot.Application.Configuration;
using TodoistBot.Infrastructure.Todoist;

public sealed class CreateTaskProjectIdTests
{
    [Fact]
    public async Task CreateTask_NullProjectId_DoesNotSendProjectId()
    {
        var (client, handler) = CreateClient();
        var result = await client.CreateTaskAsync("access", "купить молоко", null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        handler.LastBody.Should().Contain("\"content\"").And.NotContain("project_id");
    }

    [Fact]
    public async Task CreateTask_EmptyProjectId_DoesNotSendProjectId()
    {
        var (client, handler) = CreateClient();
        await client.CreateTaskAsync("access", "x", "   ", CancellationToken.None);
        handler.LastBody.Should().NotContain("project_id");
    }

    [Fact]
    public async Task CreateTask_WithProjectId_SendsProjectId()
    {
        var (client, handler) = CreateClient();
        var result = await client.CreateTaskAsync("access", "купить молоко", "p1", CancellationToken.None); // TodoistTask.ProjectId

        result.IsSuccess.Should().BeTrue();
        handler.LastBody.Should().Contain("\"project_id\":\"p1\"");
        handler.LastBody.Should().Contain("\"content\"");
        handler.LastUrl.Should().Be("https://api.todoist.com/api/v1/tasks");
        handler.LastMethod.Should().Be(HttpMethod.Post);
    }

    [Fact]
    public async Task CreateTask_ProjectBadRequest_ReturnsProjectUnavailable_NoSilentInbox()
    {
        var (client, _) = CreateClient(status: HttpStatusCode.BadRequest);
        var result = await client.CreateTaskAsync("access", "x", "gone", CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistBot.Application.Todoist.Projects.ProjectErrors.ProjectUnavailable.Code);
    }

    [Fact]
    public async Task CreateTask_NoProject_BadRequest_ReturnsCreationRejected()
    {
        var (client, _) = CreateClient(status: HttpStatusCode.BadRequest);
        var result = await client.CreateTaskAsync("access", "x", null, CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(TodoistBot.Application.Todoist.Tasks.Common.TaskErrors.CreationRejected.Code);
    }

    private static (TodoistApiClient client, RecordingHandler handler) CreateClient(HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new RecordingHandler(status);
        var http = new HttpClient(handler);
        var options = Options.Create(new TodoistOptions
        {
            ClientId = "id",
            ClientSecret = "secret",
            RedirectUri = "http://localhost/callback",
            ApiBaseUrl = "https://api.todoist.com",
        });
        return (new TodoistApiClient(http, options, NullLogger<TodoistApiClient>.Instance), handler);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        public string? LastBody { get; private set; }
        public string? LastUrl { get; private set; }
        public HttpMethod? LastMethod { get; private set; }

        public RecordingHandler(HttpStatusCode status) => _status = status;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastMethod = request.Method;
            LastUrl = request.RequestUri?.ToString();
            LastBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var response = new HttpResponseMessage(_status)
            {
                Content = new StringContent(
                    "{\"id\":\"t1\",\"content\":\"x\",\"project_id\":\"p1\",\"priority\":1,\"checked\":false}",
                    Encoding.UTF8,
                    "application/json"),
            };
            return response;
        }
    }
}
