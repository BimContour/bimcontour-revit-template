using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The discovery file is how the stdio client learns the actual port and the session token: a
///     malformed or stale file must never crash the client, and a round trip must preserve every field.
/// </summary>
public sealed class BridgeDiscoveryTests
{
    [Test]
    public async Task SaveAndLoadRoundTrip()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mcp-discovery-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "mcp-bridge.json");

        try
        {
            var discovery = new BridgeDiscovery(8123, "token-123", processId: 4242, revitVersion: "2024", documentTitle: "объект");
            discovery.Save(path);

            var loaded = BridgeDiscovery.TryLoad(path);

            await Assert.That(loaded).IsNotNull();
            await Assert.That(loaded!.Port).IsEqualTo(8123);
            await Assert.That(loaded.Token).IsEqualTo("token-123");
            await Assert.That(loaded.ProcessId).IsEqualTo(4242);
            await Assert.That(loaded.RevitVersion).IsEqualTo("2024");
            await Assert.That(loaded.DocumentTitle).IsEqualTo("объект");

            BridgeDiscovery.Delete(path);
            await Assert.That(BridgeDiscovery.TryLoad(path)).IsNull();
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task MissingFileYieldsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");

        await Assert.That(BridgeDiscovery.TryLoad(path)).IsNull();
    }

    [Test]
    public async Task MalformedFileYieldsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), "mcp-discovery-" + Guid.NewGuid().ToString("N") + ".json");

        try
        {
            File.WriteAllText(path, "{ this is not json");
            await Assert.That(BridgeDiscovery.TryLoad(path)).IsNull();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task FileWithoutAValidPortOrTokenYieldsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), "mcp-discovery-" + Guid.NewGuid().ToString("N") + ".json");

        try
        {
            File.WriteAllText(path, "{\"port\":0,\"token\":\"t\"}");
            await Assert.That(BridgeDiscovery.TryLoad(path)).IsNull();

            File.WriteAllText(path, "{\"port\":8080,\"token\":\"\"}");
            await Assert.That(BridgeDiscovery.TryLoad(path)).IsNull();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task TokenIsRandomAndLongEnough()
    {
        var first = BridgeDiscovery.CreateToken();
        var second = BridgeDiscovery.CreateToken();

        await Assert.That(first.Length).IsEqualTo(32);
        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task DefaultPathLivesInThePluginDataDirectory()
    {
        var path = BridgeDiscovery.DefaultPath;

        await Assert.That(path.EndsWith("mcp-bridge.json", StringComparison.Ordinal)).IsTrue();
        await Assert.That(path.Contains("BimContour", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task DeleteIfOwnedKeepsAnotherSessionsFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mcp-discovery-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "mcp-bridge.json");

        try
        {
            new BridgeDiscovery(8080, "owner-token").Save(path);

            // A stopping instance with another token must not remove the file of the running bridge.
            BridgeDiscovery.DeleteIfOwned(path, 8080, "another-token");
            await Assert.That(File.Exists(path)).IsTrue();

            BridgeDiscovery.DeleteIfOwned(path, 8081, "owner-token");
            await Assert.That(File.Exists(path)).IsTrue();

            BridgeDiscovery.DeleteIfOwned(path, 8080, "owner-token");
            await Assert.That(File.Exists(path)).IsFalse();
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task SessionsAreSavedListedAndDeletedPerProcess()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mcp-sessions-" + Guid.NewGuid().ToString("N"));

        try
        {
            var older = new BridgeDiscovery(8081, "aaaaaaaa-1", processId: 111, revitVersion: "2024",
                startedAt: new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero));
            var newer = new BridgeDiscovery(8082, "bbbbbbbb-2", processId: 222, revitVersion: "2025",
                startedAt: new DateTimeOffset(2026, 1, 1, 11, 0, 0, TimeSpan.Zero));

            older.SaveSession(directory);
            newer.SaveSession(directory);

            var sessions = BridgeDiscovery.LoadSessions(directory);

            await Assert.That(sessions.Count).IsEqualTo(2);
            await Assert.That(sessions[0].InstanceId).IsEqualTo(newer.InstanceId);
            await Assert.That(sessions[1].InstanceId).IsEqualTo(older.InstanceId);
            await Assert.That(sessions[0].StartedAt).IsEqualTo(newer.StartedAt);

            newer.DeleteSession(directory);
            var remaining = BridgeDiscovery.LoadSessions(directory);
            await Assert.That(remaining.Count).IsEqualTo(1);
            await Assert.That(remaining[0].InstanceId).IsEqualTo(older.InstanceId);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task InstanceIdCombinesProcessAndToken()
    {
        var discovery = new BridgeDiscovery(8080, "0123456789abcdef", processId: 4321);

        await Assert.That(discovery.InstanceId).IsEqualTo("4321-01234567");
    }

    [Test]
    public async Task MissingSessionFolderYieldsNoSessions()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mcp-missing-" + Guid.NewGuid().ToString("N"));

        await Assert.That(BridgeDiscovery.LoadSessions(directory).Count).IsEqualTo(0);
    }

    [Test]
    public async Task InvalidPortIsRejected()
    {
        ArgumentOutOfRangeException? exception = null;
        try
        {
            _ = new BridgeDiscovery(0, "token");
        }
        catch (ArgumentOutOfRangeException caught)
        {
            exception = caught;
        }

        await Assert.That(exception).IsNotNull();
    }
}
