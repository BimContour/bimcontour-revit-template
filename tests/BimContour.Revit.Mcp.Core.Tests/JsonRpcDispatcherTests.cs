using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The JSON-RPC rules of the bridge protocol live in Core now, so the wire behaviour — batches,
///     notifications, duplicate ids, error envelopes — is covered by tests instead of a live session.
/// </summary>
public sealed class JsonRpcDispatcherTests
{
    private static JsonRpcDispatcher Dispatcher(Func<JsonRpcRequest, object?> execute)
        => new(execute);

    [Test]
    public async Task SingleRequestReturnsItsResult()
    {
        var dispatcher = Dispatcher(request => new JObject { ["echo"] = request.Method });

        var response = JObject.Parse(dispatcher.ProcessPayload("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}")!);

        await Assert.That(response["id"]?.Value<int>()).IsEqualTo(1);
        await Assert.That(response["result"]?["echo"]?.Value<string>()).IsEqualTo("ping");
    }

    [Test]
    public async Task BatchReturnsOneResponsePerRequest()
    {
        var dispatcher = Dispatcher(request => request.Method);

        var response = JArray.Parse(dispatcher.ProcessPayload(
            "[{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"a\"},{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"b\"}]")!);

        await Assert.That(response.Count).IsEqualTo(2);
        await Assert.That(response[0]?["result"]?.Value<string>()).IsEqualTo("a");
        await Assert.That(response[1]?["result"]?.Value<string>()).IsEqualTo("b");
    }

    [Test]
    public async Task NotificationWithoutIdGetsNoResponse()
    {
        var dispatcher = Dispatcher(_ => "x");

        await Assert.That(dispatcher.ProcessPayload("{\"jsonrpc\":\"2.0\",\"method\":\"ping\"}")).IsNull();
    }

    [Test]
    public async Task InvalidJsonBecomesAParseError()
    {
        var dispatcher = Dispatcher(_ => "x");

        var response = JObject.Parse(dispatcher.ProcessPayload("not json at all")!);

        await Assert.That(response["error"]?["code"]?.Value<int>()).IsEqualTo(JsonRpcErrorCodes.ParseError);
    }

    [Test]
    public async Task NonObjectPayloadBecomesInvalidRequest()
    {
        var dispatcher = Dispatcher(_ => "x");

        var response = JObject.Parse(dispatcher.ProcessPayload("42")!);

        await Assert.That(response["error"]?["code"]?.Value<int>()).IsEqualTo(JsonRpcErrorCodes.InvalidRequest);
    }

    [Test]
    public async Task ProtocolExceptionBecomesItsErrorCode()
    {
        var dispatcher = Dispatcher(_ => throw new JsonRpcException(JsonRpcErrorCodes.MethodNotFound, "Method 'x' not found."));

        var response = JObject.Parse(dispatcher.ProcessPayload("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"x\"}")!);

        await Assert.That(response["id"]?.Value<int>()).IsEqualTo(7);
        await Assert.That(response["error"]?["code"]?.Value<int>()).IsEqualTo(JsonRpcErrorCodes.MethodNotFound);
        await Assert.That(response["error"]?["message"]?.Value<string>()).Contains("x");
    }

    [Test]
    public async Task UnexpectedExceptionBecomesInternalError()
    {
        var dispatcher = Dispatcher(_ => throw new InvalidOperationException("boom"));

        var response = JObject.Parse(dispatcher.ProcessPayload("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"x\"}")!);

        await Assert.That(response["error"]?["code"]?.Value<int>()).IsEqualTo(JsonRpcErrorCodes.InternalError);
        await Assert.That(response["error"]?["message"]?.Value<string>()).IsEqualTo("boom");
    }

    [Test]
    public async Task DuplicateIdsInABatchProduceTwoResponses()
    {
        var dispatcher = Dispatcher(request => request.Method);

        var response = JArray.Parse(dispatcher.ProcessPayload(
            "[{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"a\"},{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"b\"}]")!);

        await Assert.That(response.Count).IsEqualTo(2);
        await Assert.That(response[0]?["id"]?.Value<int>()).IsEqualTo(5);
        await Assert.That(response[1]?["id"]?.Value<int>()).IsEqualTo(5);
    }

    [Test]
    public async Task ParametersAndAuthReachTheExecutionCallback()
    {
        JsonRpcRequest? captured = null;
        var dispatcher = Dispatcher(request =>
        {
            captured = request;
            return "ok";
        });

        dispatcher.ProcessPayload(
            "{\"jsonrpc\":\"2.0\",\"id\":\"a\",\"method\":\"delete_element\",\"params\":{\"elementIds\":[1]},\"auth\":\"token\"}");

        await Assert.That(captured).IsNotNull();
        await Assert.That(captured!.Method).IsEqualTo("delete_element");
        await Assert.That(captured.RequestId).IsEqualTo("a");
        await Assert.That(captured.AuthToken).IsEqualTo("token");
        await Assert.That(captured.Parameters["elementIds"]?.First()?.Value<int>()).IsEqualTo(1);
    }

    [Test]
    public async Task MissingMethodIsPassedAsEmptyAndLeftToTheCaller()
    {
        JsonRpcRequest? captured = null;
        var dispatcher = Dispatcher(request =>
        {
            captured = request;
            return "ok";
        });

        dispatcher.ProcessPayload("{\"jsonrpc\":\"2.0\",\"id\":1}");

        await Assert.That(captured).IsNotNull();
        await Assert.That(captured!.Method).IsEqualTo(string.Empty);
    }
}
