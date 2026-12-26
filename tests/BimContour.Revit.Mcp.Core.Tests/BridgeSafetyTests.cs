using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Mcp.Server;

namespace BimContour.Revit.Mcp.Core.Tests;

public sealed class BridgeSafetyTests
{
    [Test]
    public async Task MissingPinnedSessionNeverSelectsTheOnlyOtherProcess()
    {
        var b = Session(2);
        var sessions = new BridgeSessionCatalog(null, "missing", () => [b]);
        await Assert.That(sessions.Selected).IsNull();
    }

    [Test]
    public async Task LostSessionRequiresExplicitReselection()
    {
        var a = Session(1);
        var b = Session(2);
        BridgeSession[] discovered = [a];
        var sessions = new BridgeSessionCatalog(null, null, () => discovered);
        await Assert.That(sessions.SelectedId).IsEqualTo(a.Id);
        discovered = [b];
        sessions.Refresh();
        await Assert.That(sessions.Selected).IsNull();
        await Assert.That(sessions.TrySelect(b.Id, out _)).IsTrue();
        await Assert.That(sessions.SelectedId).IsEqualTo(b.Id);
    }

    [Test]
    public async Task AmbiguousInitialSessionsNeverAutoSelectTheSurvivor()
    {
        var a = Session(1);
        var b = Session(2);
        BridgeSession[] discovered = [a, b];
        var sessions = new BridgeSessionCatalog(null, null, () => discovered);
        await Assert.That(sessions.Selected).IsNull();

        discovered = [b];
        sessions.Refresh();
        await Assert.That(sessions.Selected).IsNull();
        await Assert.That(sessions.TrySelect(b.Id, out _)).IsTrue();
        await Assert.That(sessions.SelectedId).IsEqualTo(b.Id);
    }

    [Test]
    public async Task MissingExplicitSessionStaysUnselectedWhenItAppearsLater()
    {
        var a = Session(1);
        var b = Session(2);
        BridgeSession[] discovered = [b];
        var sessions = new BridgeSessionCatalog(null, a.Id, () => discovered);
        await Assert.That(sessions.Selected).IsNull();
        discovered = [a, b];
        sessions.Refresh();
        await Assert.That(sessions.Selected).IsNull();
    }

    [Test]
    public async Task UnknownProfileFailsClosed()
    {
        var settings = new AppSettings();
        settings.Mcp.ToolProfile = "missing";
        settings.Mcp.AllowCodeExecution = settings.Mcp.AllowModifyingCommands = true;
        var effective = AppSettings.Normalize(settings).Mcp;
        await Assert.That(effective.ToolProfile).IsEqualTo(McpToolProfiles.Audit);
        await Assert.That(effective.AllowModifyingCommands).IsFalse();
        await Assert.That(effective.AllowCodeExecution).IsFalse();
    }

    [Test]
    public async Task SavedPowerProfileRequiresFreshCodePermission()
    {
        var settings = new AppSettings();
        settings.Mcp.ToolProfile = McpToolProfiles.Power;
        settings.Mcp.AllowCodeExecution = true;
        var effective = AppSettings.Normalize(settings).Mcp;
        await Assert.That(effective.AllowModifyingCommands).IsTrue();
        await Assert.That(effective.AllowCodeExecution).IsFalse();
    }

    [Test]
    public async Task RejectedAndExpiredRequestsNeverReachTheHandler()
    {
        var slot = new ExternalEventSlot<object>();
        slot.SetAccepting(true);
        var expired = new object();
        await Assert.That(slot.TrySchedule(expired, () => false)).IsFalse();
        await Assert.That(slot.Take()).IsNull();
        await Assert.That(slot.TrySchedule(expired, () => true)).IsTrue();
        await Assert.That(slot.Cancel(expired)).IsTrue();
        await Assert.That(slot.Take()).IsNull();
        var next = new object();
        await Assert.That(slot.TrySchedule(next, () => true)).IsTrue();
        await Assert.That(slot.Cancel(expired)).IsFalse();
        await Assert.That(ReferenceEquals(slot.Take(), next)).IsTrue();
        await Assert.That(slot.Cancel(next)).IsFalse();
        await Assert.That(slot.TrySchedule(expired, () => true)).IsFalse();
        slot.Finish();
        await Assert.That(slot.TrySchedule(expired, () => true)).IsTrue();
        await Assert.That(ReferenceEquals(slot.SetAccepting(false), expired)).IsTrue();
        await Assert.That(slot.Take()).IsNull();
    }

    private static BridgeSession Session(int pid) => new(new BridgeDiscovery(8080, "test-token", pid), true);
}
