using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The timing policy must keep the stdio client waiting longer than every server-side wait:
///     otherwise the client times out while Revit is still working, the socket answer is dropped and
///     the next request queues behind a command nobody reads. These tests make the invariant explicit
///     so changing one timeout does not silently break the sessions.
/// </summary>
public sealed class BridgeTimingTests
{
    [Test]
    public async Task ClientWaitExceedsEveryServerSideWait()
    {
        var clientWait = BridgeTiming.ClientResponseMilliseconds;
        var serverWait = BridgeTiming.MaximumServerWaitMilliseconds;

        await Assert.That(clientWait).IsGreaterThan(serverWait);
    }

    [Test]
    public async Task ServerSideWaitsArePositive()
    {
        var command = BridgeTiming.CommandWaitMilliseconds;
        var skill = BridgeTiming.SkillWaitMilliseconds;
        var code = BridgeTiming.CodeWaitMilliseconds;
        var grace = BridgeTiming.CompletionGraceMilliseconds;

        await Assert.That(command).IsGreaterThan(0);
        await Assert.That(skill).IsGreaterThan(0);
        await Assert.That(code).IsGreaterThan(0);
        await Assert.That(grace).IsGreaterThan(0);
    }

    [Test]
    public async Task MaximumServerWaitIsTheLongestWaitPlusTheGrace()
    {
        var command = BridgeTiming.CommandWaitMilliseconds;
        var skill = BridgeTiming.SkillWaitMilliseconds;
        var code = BridgeTiming.CodeWaitMilliseconds;
        var grace = BridgeTiming.CompletionGraceMilliseconds;
        var reported = BridgeTiming.MaximumServerWaitMilliseconds;

        var expected = Math.Max(Math.Max(command, skill), code) + grace;

        await Assert.That(reported).IsEqualTo(expected);
        await Assert.That(reported).IsGreaterThanOrEqualTo(code);
    }

    [Test]
    public async Task SkillWaitCoversModelWideOperations()
    {
        // ТЭП and отсечки read the whole model; the skill budget must not collapse to the command one.
        var command = BridgeTiming.CommandWaitMilliseconds;
        var skill = BridgeTiming.SkillWaitMilliseconds;

        await Assert.That(skill).IsGreaterThanOrEqualTo(command);
    }
}
