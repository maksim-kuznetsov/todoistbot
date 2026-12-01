namespace TodoistBot.UnitTests.Projects;

using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TodoistBot.Application.Commands.Help;
using TodoistBot.Application.Commands.Start;
using TodoistBot.Application.Routing;
using TodoistBot.Domain.Abstractions;
using TodoistBot.UnitTests.Tasks;

public sealed class ProjectHelpStartTests
{
    [Fact]
    public async Task Help_ListsProject_Command()
    {
        var sender = Substitute.For<TodoistBot.Application.Abstractions.ITelegramMessageSender>();
        var handler = new HelpCommandHandler(sender, NullLogger<HelpCommandHandler>.Instance);
        var context = new TaskTestContext();

        await handler.HandleAsync(context.Context("/help"), CancellationToken.None);

        await sender.Received(1).SendTextAsync(
            context.Context("/help").TelegramUserId,
            Arg.Is<string>(t => t.Contains("/project") && t.Contains("/add") && t.Contains("Входящие")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_ActiveBinding_ListsProject()
    {
        var sender = Substitute.For<TodoistBot.Application.Abstractions.ITelegramMessageSender>();
        var bindings = Substitute.For<ITodoistBindingRepository>();
        var context = new TaskTestContext();
        bindings.GetByTelegramUserIdAsync(Arg.Any<Domain.ValueObjects.TelegramUserId>(), Arg.Any<CancellationToken>())
            .Returns(context.Binding);
        var handler = new StartCommandHandler(sender, bindings, NullLogger<StartCommandHandler>.Instance);

        await handler.HandleAsync(context.Context("/start"), CancellationToken.None);

        await sender.Received(1).SendTextAsync(
            context.Context("/start").TelegramUserId,
            Arg.Is<string>(t => t.Contains("/project")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Help_DoesNotLeakSecrets()
    {
        var help = HelpMessages.BuildHelp();
        help.Should().NotContain("token").And.NotContain("secret").And.NotContain("AccessToken").And.NotContain("RefreshToken");
    }
}
