using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.Ui.Core.Tests;

public sealed class DelayedProgressGateTests
{
    private sealed class Display : IDisposable
    {
        public int Closed { get; private set; }
        public void Dispose() => Closed++;
    }

    private sealed class Clock
    {
        public readonly Queue<Action> Ticks = new();
        public readonly List<Display> Shown = new();
        public readonly DelayedProgressGate Gate;

        public Clock()
        {
            Gate = new DelayedProgressGate(400, (callback, delay) =>
            {
                if (delay != 400) throw new InvalidOperationException();
                Ticks.Enqueue(callback);
                return new Display();
            });
        }

        public Display Show()
        {
            var display = new Display();
            Shown.Add(display);
            return display;
        }
    }

    [Test]
    public async Task FastWorkAndLateTimerCannotFlashOrReplaceNewWork()
    {
        var clock = new Clock();
        clock.Gate.Begin(clock.Show).Dispose();
        using var next = clock.Gate.Begin(clock.Show);
        clock.Ticks.Dequeue()();
        await Assert.That(clock.Shown.Count).IsEqualTo(0);
        clock.Ticks.Dequeue()();
        await Assert.That(clock.Shown.Count).IsEqualTo(1);
    }

    [Test]
    public async Task NestedActionsShowOnceAndCloseWhenLastLeaseEnds()
    {
        var clock = new Clock();
        var first = clock.Gate.Begin(clock.Show);
        var second = clock.Gate.Begin(clock.Show);
        clock.Ticks.Dequeue()();
        first.Dispose();
        first.Dispose();
        await Assert.That(clock.Shown.Single().Closed).IsEqualTo(0);
        second.Dispose();
        await Assert.That(clock.Shown.Single().Closed).IsEqualTo(1);
        await Assert.That(clock.Ticks.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ExplicitProgressPreemptsFallbackAndRestartsDelayOnlyAfterLastClose()
    {
        var clock = new Clock();
        using var action = clock.Gate.Begin(clock.Show);
        clock.Ticks.Dequeue()();
        var first = clock.Gate.Suppress();
        var second = clock.Gate.Suppress();
        first.Dispose();
        await Assert.That(clock.Shown.Single().Closed).IsEqualTo(1);
        await Assert.That(clock.Ticks.Count).IsEqualTo(0);
        second.Dispose();
        clock.Ticks.Dequeue()();
        await Assert.That(clock.Shown.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ExistingProgressCoversQueuedWorkWithoutSecondTimer()
    {
        var clock = new Clock();
        using (clock.Gate.Suppress())
        using (clock.Gate.Begin(clock.Show)) { }
        await Assert.That(clock.Ticks.Count).IsEqualTo(0);
    }

    [Test]
    public async Task FailureUnwindsAndNextRunStillWorks()
    {
        var clock = new Clock();
        try
        {
            using var work = clock.Gate.Begin(clock.Show);
            clock.Ticks.Dequeue()();
            throw new InvalidOperationException();
        }
        catch (InvalidOperationException) { }
        await Assert.That(clock.Shown.Single().Closed).IsEqualTo(1);
        using var next = clock.Gate.Begin(clock.Show);
        clock.Ticks.Dequeue()();
        await Assert.That(clock.Shown.Count).IsEqualTo(2);
    }
}
