using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Server;

/// <summary>Thrown when the bridge is unreachable or answers with a JSON-RPC error.</summary>
internal sealed class BridgeException : Exception
{
    public BridgeException(string message) : base(message)
    {
    }
}

/// <summary>
///     Minimal TCP client for the BimContour bridge: one JSON-RPC request per connection, serialized
///     so two tool calls never share a socket. The connection is short-lived on purpose — the bridge
///     is local, and a stale connection after a Revit restart would otherwise fail every later call.
/// </summary>
internal sealed class BridgeClient
{
    private readonly int _port;
    private readonly string? _token;
    private string? _documentId;
    private readonly object _gate = new();

    public BridgeClient(int port, string? token = null)
    {
        _port = port;
        _token = string.IsNullOrWhiteSpace(token) ? null : token;
    }

    /// <summary>Sends one request and returns its <c>result</c>; throws <see cref="BridgeException" /> on error.</summary>
    public JToken Send(string method, JObject? arguments)
    {
        lock (_gate)
        {
            var status = method == "bridge_status";
            var discovery = status || method is "list_commands" or "bridge_capabilities";
            if (!discovery && _documentId is null)
                Send("bridge_status", null);
            using var client = new TcpClient();

            // The client must outwait every server-side wait (command, skill, code script), otherwise
            // it gives up while Revit is still working (see BridgeTiming).
            client.ReceiveTimeout = BridgeTiming.ClientResponseMilliseconds;
            client.SendTimeout = 30000;

            try
            {
                client.Connect(IPAddress.Loopback, _port);
            }
            catch (Exception exception) when (exception is SocketException || exception is IOException)
            {
                throw new BridgeException(
                    $"Cannot connect to the BimContour bridge at 127.0.0.1:{_port}. Start Revit, open the MCP plugin window and make sure the bridge is running on that port. ({exception.Message})");
            }

            var request = new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = Guid.NewGuid().ToString("N"),
                ["method"] = method
            };

            if (!discovery && _documentId is not null) request["documentId"] = _documentId;
            if (arguments is not null) request["params"] = arguments;

            // The bridge rejects a request without the session token published in the discovery file.
            if (_token is not null) request["auth"] = _token;

            var payload = Encoding.UTF8.GetBytes(request.ToString(Formatting.None));
            var stream = client.GetStream();

            try
            {
                stream.Write(payload, 0, payload.Length);
                stream.Flush();

                var response = ReadResponse(stream);
                if (response["error"] is JObject error)
                {
                    var message = error["message"]?.Value<string>() ?? "The Revit bridge returned an error.";
                    throw new BridgeException(message);
                }

                if (status) _documentId = response["result"]?["documentId"]?.Value<string>();
                if (method == "activate_document" || (method == "invoke_command" && arguments?["commandName"]?.Value<string>() == "activate_document"))
                    _documentId = null;
                return response["result"] ?? JValue.CreateNull();
            }
            catch (BridgeException)
            {
                throw;
            }
            catch (Exception exception) when (exception is IOException || exception is SocketException)
            {
                throw new BridgeException(
                    $"The Revit bridge did not answer within {BridgeTiming.ClientResponseMilliseconds / 1000} s or the connection failed: {exception.Message}");
            }
        }
    }

    public void ResetDocument()
    {
        lock (_gate) _documentId = null;
    }

    private static JObject ReadResponse(NetworkStream stream)
    {
        var buffer = new byte[8192];
        var framer = new BridgeMessageFramer();

        while (true)
        {
            while (framer.TryDequeue(out var message))
            {
                if (message is null) continue;

                try
                {
                    return JObject.Parse(message);
                }
                catch (JsonException exception)
                {
                    throw new BridgeException($"The Revit bridge returned invalid JSON: {exception.Message}");
                }
            }

            if (framer.IsOverflowed)
                throw new BridgeException("The Revit bridge response is too large.");

            var read = stream.Read(buffer, 0, buffer.Length);
            if (read <= 0)
                throw new BridgeException("The Revit bridge closed the connection before answering.");

            framer.Append(buffer, read);
        }
    }
}
