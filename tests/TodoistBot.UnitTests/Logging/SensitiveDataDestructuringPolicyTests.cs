namespace TodoistBot.UnitTests.Logging;

using FluentAssertions;
using Serilog.Core;
using Serilog.Events;
using TodoistBot.Bot.Logging;

public sealed class SensitiveDataDestructuringPolicyTests
{
    private readonly SensitiveDataDestructuringPolicy _policy = new();
    private readonly FakePropertyValueFactory _factory = new();

    [Theory]
    [InlineData("AccessToken")]
    [InlineData("RefreshToken")]
    [InlineData("ClientSecret")]
    [InlineData("OAuthState")]
    [InlineData("AuthorizationCode")]
    [InlineData("Content")]
    [InlineData("TaskTitle")]
    [InlineData("ProjectName")]
    [InlineData("DueDate")]
    public void TryDestructure_MasksSensitiveProperties(string propertyName)
    {
        var payload = CreatePayload(propertyName, "super-secret");

        var handled = _policy.TryDestructure(payload, _factory, out var result);

        handled.Should().BeTrue();
        var structure = result.Should().BeOfType<StructureValue>().Subject;
        var property = structure.Properties.Single(item => item.Name == propertyName);
        property.Value.Should().BeOfType<ScalarValue>().Which.Value.Should().Be("***");
    }

    [Fact]
    public void TryDestructure_DoesNotHandleObjectsWithoutSensitiveProperties()
    {
        var handled = _policy.TryDestructure(new NonSensitivePayload("visible"), _factory, out var result);

        handled.Should().BeFalse();
        result.Should().BeNull();
    }

    [Fact]
    public void TryDestructure_MasksRealBindingSecretPropertyNames()
    {
        // Реальные имена в TodoistBinding: точное совпадение раньше не срабатывало, и объект
        // логировался целиком (FR-009). Проверяем маскирование по подстроке.
        var payload = new BindingPayload(
            AccessTokenProtected: "access",
            RefreshTokenProtected: "refresh",
            UnlinkRequestTokenHash: "hash");

        var handled = _policy.TryDestructure(payload, _factory, out var result);

        handled.Should().BeTrue();
        var structure = result.Should().BeOfType<StructureValue>().Subject;
        structure.Properties.Single(p => p.Name == nameof(BindingPayload.AccessTokenProtected)).Value
            .Should().BeOfType<ScalarValue>().Which.Value.Should().Be("***");
        structure.Properties.Single(p => p.Name == nameof(BindingPayload.RefreshTokenProtected)).Value
            .Should().BeOfType<ScalarValue>().Which.Value.Should().Be("***");
        structure.Properties.Single(p => p.Name == nameof(BindingPayload.UnlinkRequestTokenHash)).Value
            .Should().BeOfType<ScalarValue>().Which.Value.Should().Be("***");
        structure.Properties.Single(p => p.Name == nameof(BindingPayload.TodoistUserId)).Value
            .Should().BeOfType<ScalarValue>().Which.Value.Should().Be("owner");
    }

    private static object CreatePayload(string propertyName, string value)
    {
        var type = propertyName switch
        {
            "AccessToken" => typeof(AccessTokenPayload),
            "RefreshToken" => typeof(RefreshTokenPayload),
            "ClientSecret" => typeof(ClientSecretPayload),
            "OAuthState" => typeof(OAuthStatePayload),
            "AuthorizationCode" => typeof(AuthorizationCodePayload),
            "Content" => typeof(ContentPayload),
            "TaskTitle" => typeof(TaskTitlePayload),
            "ProjectName" => typeof(ProjectNamePayload),
            "DueDate" => typeof(DueDatePayload),
            _ => throw new ArgumentOutOfRangeException(nameof(propertyName)),
        };

        return Activator.CreateInstance(type, value)!;
    }

    private sealed class FakePropertyValueFactory : ILogEventPropertyValueFactory
    {
        public LogEventPropertyValue CreatePropertyValue(object? value, bool destructureObjects = false)
            => new ScalarValue(value);
    }

    private sealed record NonSensitivePayload(string Value);

    private sealed record BindingPayload(
        string AccessTokenProtected,
        string RefreshTokenProtected,
        string UnlinkRequestTokenHash)
    {
        public string TodoistUserId { get; init; } = "owner";
    }

    private sealed record AccessTokenPayload(string AccessToken);

    private sealed record RefreshTokenPayload(string RefreshToken);

    private sealed record ClientSecretPayload(string ClientSecret);

    private sealed record OAuthStatePayload(string OAuthState);

    private sealed record AuthorizationCodePayload(string AuthorizationCode);

    private sealed record ContentPayload(string Content);

    private sealed record TaskTitlePayload(string TaskTitle);

    private sealed record ProjectNamePayload(string ProjectName);

    private sealed record DueDatePayload(string DueDate);
}