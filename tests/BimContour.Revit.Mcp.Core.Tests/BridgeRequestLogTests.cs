using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The request journal is a bounded ring: a long session must not grow with every call, and the
///     agent diagnostics need the newest requests first.
/// </summary>
public sealed class BridgeRequestLogTests
{
    private static BridgeRequestEntry Entry(int index, BridgeRequestStatus status = BridgeRequestStatus.Ok)
        => new(
            DateTimeOffset.UnixEpoch.AddSeconds(index),
            requestId: index.ToString(),
            method: "delete_element",
            durationMilliseconds: index,
            status);

    [Test]
    public async Task EmptyJournalHasNoEntries()
    {
        var log = new BridgeRequestLog();

        await Assert.That(log.Count).IsEqualTo(0);
        await Assert.That(log.Snapshot().Count).IsEqualTo(0);
        await Assert.That(log.Capacity).IsEqualTo(BridgeRequestLog.DefaultCapacity);
    }

    [Test]
    public async Task EntriesComeBackNewestFirst()
    {
        var log = new BridgeRequestLog(5);
        log.Add(Entry(1));
        log.Add(Entry(2));
        log.Add(Entry(3));

        var snapshot = log.Snapshot();

        await Assert.That(snapshot.Count).IsEqualTo(3);
        await Assert.That(snapshot[0].RequestId).IsEqualTo("3");
        await Assert.That(snapshot[2].RequestId).IsEqualTo("1");
    }

    [Test]
    public async Task FullJournalOverwritesTheOldestEntry()
    {
        var log = new BridgeRequestLog(3);
        for (var index = 1; index <= 5; index++) log.Add(Entry(index));

        var snapshot = log.Snapshot();

        await Assert.That(log.Count).IsEqualTo(3);
        await Assert.That(snapshot.Count).IsEqualTo(3);
        await Assert.That(snapshot[0].RequestId).IsEqualTo("5");
        await Assert.That(snapshot[2].RequestId).IsEqualTo("3");
    }

    [Test]
    public async Task StatusAndMessageArePreserved()
    {
        var log = new BridgeRequestLog();
        log.Add(new BridgeRequestEntry(
            DateTimeOffset.UnixEpoch,
            "abc",
            "invoke_command",
            42,
            BridgeRequestStatus.Declined,
            commandName: "delete_element",
            message: "не подтверждена"));

        var entry = log.Snapshot()[0];

        await Assert.That(entry.Status).IsEqualTo(BridgeRequestStatus.Declined);
        await Assert.That(entry.CommandName).IsEqualTo("delete_element");
        await Assert.That(entry.Message).IsEqualTo("не подтверждена");
        await Assert.That(entry.DurationMilliseconds).IsEqualTo(42);
    }

    [Test]
    public async Task NonPositiveCapacityIsRejected()
    {
        ArgumentOutOfRangeException? exception = null;
        try
        {
            _ = new BridgeRequestLog(0);
        }
        catch (ArgumentOutOfRangeException caught)
        {
            exception = caught;
        }

        await Assert.That(exception).IsNotNull();
    }
}
