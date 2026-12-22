using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The journal status must distinguish a declined confirmation, a busy bridge and a schema
///     mistake from a real Revit failure: the user and the agent read the journal to decide what to
///     do next.
/// </summary>
public sealed class BridgeRequestStatusMapTests
{
    [Test]
    public async Task SchemaMistakeIsInvalid()
    {
        await Assert.That(BridgeRequestStatusMap.FromErrorCode(JsonRpcErrorCodes.InvalidParams))
            .IsEqualTo(BridgeRequestStatus.Invalid);
    }

    [Test]
    public async Task BusyBridgeIsBusy()
    {
        await Assert.That(BridgeRequestStatusMap.FromErrorCode(JsonRpcErrorCodes.ServerBusy))
            .IsEqualTo(BridgeRequestStatus.Busy);
    }

    [Test]
    public async Task DeclinedConfirmationIsDeclined()
    {
        await Assert.That(BridgeRequestStatusMap.FromErrorCode(JsonRpcErrorCodes.UserDeclined))
            .IsEqualTo(BridgeRequestStatus.Declined);
    }

    [Test]
    public async Task EverythingElseIsAnError()
    {
        foreach (var code in new[]
                 {
                     JsonRpcErrorCodes.InternalError,
                     JsonRpcErrorCodes.MethodNotFound,
                     JsonRpcErrorCodes.Unauthorized,
                     JsonRpcErrorCodes.ParseError
                 })
        {
            await Assert.That(BridgeRequestStatusMap.FromErrorCode(code)).IsEqualTo(BridgeRequestStatus.Error);
        }
    }
}
