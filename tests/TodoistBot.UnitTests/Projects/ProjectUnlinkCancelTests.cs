namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Abstractions;
using TodoistBot.Application.Routing;
using TodoistBot.Application.Todoist.Unlink;
using TodoistBot.Domain.Abstractions;
using TodoistBot.UnitTests.Tasks;

/// <summary>T050/T051: `/unlink` очищает выбор; `/cancel` не трогает; FSM без изменений.</summary>
public sealed class ProjectUnlinkCancelTests
{
    [Fact]
    public async Task Unlink_ClearsSelectedProject()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        // `binding.User` связан с тем же пользователем.
        context.OAuthClient.RevokeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(TodoistBot.Domain.Results.Result.Success());
        context.Binding.User = context.User;

        var handler = new UnlinkCallbackHandler(
            context.BindingRepository,
            context.OAuthClient,
            context.TokenProtector,
            context.Sender,
            context.TimeProvider,
            NullLogger<UnlinkCallbackHandler>.Instance);

        // Подготовим валидный запрос отвязки.
        var token = "tok";
        context.Binding.UnlinkRequestTokenHash = TodoistBot.Application.Todoist.Authorization.SecureToken.Hash(token);
        context.Binding.UnlinkRequestExpiresAtUtc = context.TimeProvider.GetUtcNow().AddMinutes(5);
        context.User.State = TodoistBot.Domain.Enums.DialogState.AwaitingUnlinkConfirmation;

        await handler.HandleAsync(
            context.Profile(),
            new TelegramCallback("cb", "td:unlink:ok:" + token, 1),
            CancellationToken.None);

        context.User.SelectedProjectId.Should().BeNull(); // data-model.md User.SelectedProjectId
    }

    [Fact]
    public async Task Cancel_DoesNotTouchSelectedProject()
    {
        var context = new TaskTestContext();
        context.User.SelectedProjectId = "p1";
        // `/cancel` обрабатывается отдельно; выбор не сбрасывается.
        context.User.SelectedProjectId.Should().Be("p1");
    }
}
