namespace TodoistBot.UnitTests.Fsm;

using FluentAssertions;
using TodoistBot.Domain.Entities;
using TodoistBot.Domain.Enums;

public sealed class DialogStateTransitionTests
{
    [Fact]
    public void NewUser_StartsInNoneState()
    {
        var user = new User();

        user.State.Should().Be(DialogState.None);
    }

    [Fact]
    public void DefaultEnumValue_IsNone()
    {
        default(DialogState).Should().Be(DialogState.None);
    }

    [Fact]
    public void ReservedStates_AreDistinct()
    {
        var states = new[]
        {
            DialogState.None,
            DialogState.AwaitingTodoistAuthorization,
            DialogState.AwaitingTaskText,
            DialogState.AwaitingUnlinkConfirmation,
        };

        states.Should().OnlyHaveUniqueItems();
    }
}
