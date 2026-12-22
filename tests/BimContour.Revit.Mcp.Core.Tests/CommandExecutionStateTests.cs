using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The per-command state machine behind the bridge: one pending request at a time, and a request
///     cancelled after its wait expired is skipped by the event guard instead of running later with the
///     next request's parameters.
/// </summary>
public sealed class CommandExecutionStateTests
{
    [Test]
    public async Task SecondRequestIsRejectedWhileTheFirstIsPending()
    {
        var state = new CommandExecutionState();

        await Assert.That(state.TryBegin(out var first)).IsTrue();
        await Assert.That(state.IsBusy).IsTrue();

        // The first request's event is still queued in Revit: overwriting its parameters would make
        // the queued call execute the second request's data, so the second call must be refused.
        await Assert.That(state.TryBegin(out _)).IsFalse();

        state.Complete(first);
        await Assert.That(state.IsBusy).IsFalse();
        await Assert.That(state.TryBegin(out _)).IsTrue();
    }

    [Test]
    public async Task QueuedRequestIsCancelledAndTheGuardSkipsIt()
    {
        var state = new CommandExecutionState();
        state.TryBegin(out var request);

        await Assert.That(state.OnTimeout(request)).IsEqualTo(CommandTimeoutOutcome.Cancelled);

        // The guard runs later: it must not execute the Revit work of a cancelled request.
        await Assert.That(state.TryStartExecution()).IsFalse();
        await Assert.That(state.IsBusy).IsFalse();

        // The slot is free again for the next call.
        await Assert.That(state.TryBegin(out _)).IsTrue();
    }

    [Test]
    public async Task StartedRequestIsNotCancelled()
    {
        var state = new CommandExecutionState();
        state.TryBegin(out var request);

        await Assert.That(state.TryStartExecution()).IsTrue();
        await Assert.That(state.OnTimeout(request)).IsEqualTo(CommandTimeoutOutcome.Started);

        state.FinishExecution();
        await Assert.That(state.IsBusy).IsFalse();
    }

    [Test]
    public async Task RequestFinishedAtTheDeadlineReportsCompletion()
    {
        var state = new CommandExecutionState();
        state.TryBegin(out var request);
        state.TryStartExecution();
        state.FinishExecution();

        // The guard finished between the failed wait and the timeout bookkeeping.
        await Assert.That(state.OnTimeout(request)).IsEqualTo(CommandTimeoutOutcome.Completed);
    }

    [Test]
    public async Task StaleCompleteDoesNotClearANewerRequest()
    {
        var state = new CommandExecutionState();
        state.TryBegin(out var first);
        state.Complete(first);

        state.TryBegin(out var second);
        state.Complete(first);

        await Assert.That(state.IsBusy).IsTrue();
        state.Complete(second);
        await Assert.That(state.IsBusy).IsFalse();
    }

    [Test]
    public async Task GuardWithoutAPendingRequestDoesNothing()
    {
        var state = new CommandExecutionState();

        await Assert.That(state.TryStartExecution()).IsFalse();
        await Assert.That(state.IsBusy).IsFalse();
    }
}
