using Ruedi.Core.Actions;

namespace Ruedi.Tests;

public class ActionPolicyTests
{
    [Fact]
    public async Task RunGuardedAsync_ReturnsTheActionsOutcome()
    {
        Assert.Equal(ActionOutcome.Copied, await ActionPolicy.RunGuardedAsync(() => Task.FromResult(ActionOutcome.Copied)));
    }

    [Fact]
    public async Task RunGuardedAsync_ActionThatThrowsSynchronously_Failed()
    {
        Assert.Equal(
            ActionOutcome.Failed,
            await ActionPolicy.RunGuardedAsync(() => throw new InvalidOperationException("provider bug")));
    }

    [Fact]
    public async Task RunGuardedAsync_ActionThatFaultsLater_Failed()
    {
        static async Task<ActionOutcome> Faulting()
        {
            await Task.Yield();
            throw new InvalidOperationException("provider bug");
        }

        Assert.Equal(ActionOutcome.Failed, await ActionPolicy.RunGuardedAsync(Faulting));
    }

    [Fact]
    public async Task RunGuardedAsync_CancelledAction_Cancelled()
    {
        Assert.Equal(
            ActionOutcome.Cancelled,
            await ActionPolicy.RunGuardedAsync(() => Task.FromCanceled<ActionOutcome>(new CancellationToken(canceled: true))));
    }
}
