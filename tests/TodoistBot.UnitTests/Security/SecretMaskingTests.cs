namespace TodoistBot.UnitTests.Security;

using FluentAssertions;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Todoist.Tasks.Common;

/// <summary>
/// Автогенерируемый <c>ToString()</c> у record печатает все свойства, поэтому token-содержащие
/// типы обязаны маскировать секреты, чтобы случайное логирование не раскрыло токены (FR-009).
/// </summary>
public sealed class SecretMaskingTests
{
    [Fact]
    public void TodoistTokenSet_ToString_MasksTokens()
    {
        var tokenSet = new TodoistTokenSet(
            AccessToken: "access-secret",
            RefreshToken: "refresh-secret",
            ExpiresAtUtc: DateTimeOffset.UnixEpoch,
            Scope: "data:read_write");

        var text = tokenSet.ToString();

        text.Should().NotContain("access-secret").And.NotContain("refresh-secret");
        text.Should().Contain("***");
        text.Should().Contain("data:read_write");
    }

    [Fact]
    public void TodoistAccessContext_ToString_MasksAccessToken()
    {
        var context = new TodoistAccessContext("access-secret", "todoist-user");

        var text = context.ToString();

        text.Should().NotContain("access-secret");
        text.Should().Contain("todoist-user");
        text.Should().Contain("***");
    }
}
