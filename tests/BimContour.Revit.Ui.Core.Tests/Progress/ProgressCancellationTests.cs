using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.Ui.Core.Tests.Progress;

public sealed class ProgressCancellationTests
{
    [Test]
    public async Task CancelRequestsCancellationTokenWithoutClosingTheSession()
    {
        var state = new ProgressCancellation();
        var token = state.Token;

        state.RequestCancel();

        await Assert.That(token.IsCancellationRequested).IsTrue();
        await Assert.That(state.IsClosed).IsFalse();
    }

    [Test]
    public async Task ClosingTheProgressWindowAlsoCancelsTheRunningOperation()
    {
        var state = new ProgressCancellation();
        var token = state.Token;

        state.NotifyClosed();

        await Assert.That(state.IsClosed).IsTrue();
        await Assert.That(token.IsCancellationRequested).IsTrue();
    }

    [Test]
    public async Task RepeatedExecutionGetsAFreshTokenEvenAfterCloseAndCancel()
    {
        var first = new ProgressCancellation();
        var firstToken = first.Token;
        first.RequestCancel();
        first.NotifyClosed();

        var second = new ProgressCancellation();
        await Assert.That(firstToken.IsCancellationRequested).IsTrue();
        await Assert.That(second.Token.IsCancellationRequested).IsFalse();
        await Assert.That(second.IsClosed).IsFalse();
    }
}
