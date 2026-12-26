using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Mcp.Server;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Tests;

public sealed class McpProtocolTests
{
    [Test]
    public async Task NegotiatesOnlyExplicitlySupportedRevisions()
    {
        foreach (var version in McpProtocol.SupportedVersions)
            await Assert.That(McpProtocol.Negotiate(version)).IsEqualTo(version);

        await Assert.That(McpProtocol.Negotiate("2099-01-01")).IsEqualTo(McpProtocol.FallbackVersion);
        await Assert.That(McpProtocol.Negotiate(null)).IsEqualTo(McpProtocol.FallbackVersion);
        await Assert.That(McpProtocol.Negotiate("2025-06-18")).IsEqualTo("2025-06-18");
    }

    [Test]
    public async Task CatalogFingerprintIncludesSchemaAndSessionCapability()
    {
        var schema = new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject { ["ids"] = new JObject { ["type"] = "array" } }
        };
        var commands = new JArray(new JObject
        {
            ["name"] = "revit_delete_elements",
            ["description"] = "Delete.",
            ["readOnly"] = false,
            ["inputSchema"] = schema
        });
        var original = McpToolCatalogFingerprint.Compute(commands, codeEnabled: false);

        await Assert.That(McpToolCatalogFingerprint.Compute((JArray)commands.DeepClone(), false)).IsEqualTo(original);
        await Assert.That(McpToolCatalogFingerprint.Compute(commands, codeEnabled: true)).IsNotEqualTo(original);

        schema["properties"]!["ids"]!["type"] = "string";
        await Assert.That(McpToolCatalogFingerprint.Compute(commands, false)).IsNotEqualTo(original);

        ((JObject)commands[0]!).Remove("inputSchema");
        await Assert.That(McpToolCatalogFingerprint.Compute(commands, false)).IsNotEqualTo(original);

        await Assert.That(McpToolCatalogFingerprint.Compute(new JArray(), false)).IsNotEqualTo(original);
    }

    [Test]
    public async Task StdioNegotiationNeverEchoesAnUnknownVersion()
    {
        using var bridge = new FakeBridge();
        bridge.Commands.Add(Command("revit_probe"));
        using var server = new TestStdio(bridge, bridge.Commands);

        var unsupported = await server.Request(new JObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "initialize",
            ["params"] = new JObject { ["protocolVersion"] = "2099-01-01" }
        });
        await Assert.That(unsupported["result"]?["protocolVersion"]?.Value<string>()).IsEqualTo(McpProtocol.FallbackVersion);

        foreach (var version in McpProtocol.SupportedVersions)
        {
            var supported = await server.Request(new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = version,
                ["method"] = "initialize",
                ["params"] = new JObject { ["protocolVersion"] = version }
            });
            await Assert.That(supported["result"]?["protocolVersion"]?.Value<string>()).IsEqualTo(version);
        }
    }

    [Test]
    public async Task StdioIgnoresNotificationsAndHidesCodeUntilTheSessionAllowsIt()
    {
        using var bridge = new FakeBridge();
        bridge.Commands.Add(Command("revit_probe"));
        using var server = new TestStdio(bridge, bridge.Commands);

        server.Send(new JObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = "notifications/initialized"
        });
        var first = await server.Call("tools/list");
        var names = Names(first);
        await Assert.That(names.Contains("send_code")).IsFalse();
        await Assert.That(names.Contains("revit_probe")).IsTrue();
        await Assert.That(names.Contains("bridge_status")).IsTrue();

        bridge.CodeEnabled = true;
        await server.WaitForNotification();

        var second = await server.Call("tools/list");
        await Assert.That(Names(second).Contains("send_code")).IsTrue();

        var direct = await server.Request(new JObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 77,
            ["method"] = "tools/call",
            ["params"] = new JObject
            {
                ["name"] = "revit_probe",
                ["arguments"] = new JObject { ["value"] = "hello" }
            }
        });
        await Assert.That(direct["result"]?["isError"]?.Value<bool>()).IsFalse();
        await Assert.That(bridge.Methods.Contains("revit_probe")).IsTrue();
    }

    [Test]
    public async Task ToolCatalogNotificationsFollowSchemaAndPermissionChanges()
    {
        using var bridge = new FakeBridge();
        var probe = Command("revit_probe");
        bridge.Commands.Add(probe);
        using var server = new TestStdio(bridge, bridge.Commands);

        var initial = Names(await server.Call("tools/list"));
        await Assert.That(initial.Contains("revit_probe")).IsTrue();

        // A schema-only change used to keep the old name|readOnly fingerprint and stay invisible.
        probe["inputSchema"]!["properties"] = new JObject
        {
            ["newArgument"] = new JObject { ["type"] = "string" }
        };
        await server.WaitForNotification();

        bridge.Commands.Remove(probe);
        await server.WaitForNotification();
        var afterRevoke = Names(await server.Call("tools/list"));
        await Assert.That(afterRevoke.Contains("revit_probe")).IsFalse();
    }

    [Test]
    public async Task BridgeClientBindsModelWritesToTheReportedDocument()
    {
        using var bridge = new FakeBridge();
        var client = new BridgeClient(bridge.Port, "token");
        bridge.DocumentId = "document-a";

        client.Send("revit_probe", new JObject());
        await Assert.That(bridge.Methods.ToArray()).IsEquivalentTo(new[] { "bridge_status", "revit_probe" });
        await Assert.That(bridge.Requests.Last()["documentId"]?.Value<string>()).IsEqualTo("document-a");
        await Assert.That(bridge.Requests.Last()["auth"]?.Value<string>()).IsEqualTo("token");

        bridge.DocumentId = "document-b";
        client.Send("bridge_status", null);
        client.Send("revit_probe", new JObject());
        await Assert.That(bridge.Requests.Last()["documentId"]?.Value<string>()).IsEqualTo("document-b");
    }

    private static JObject Command(string name, bool readOnly = false) => new()
    {
        ["name"] = name,
        ["description"] = name,
        ["readOnly"] = readOnly,
        ["inputSchema"] = new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject(),
            ["additionalProperties"] = true
        }
    };

    private static List<string> Names(JObject response)
    {
        var result = response["result"] as JObject ?? response;
        var tools = result["tools"] as JArray ?? result["structuredContent"]?["tools"] as JArray ?? new JArray();
        return tools.Select(tool => tool?["name"]?.Value<string>() ?? string.Empty).ToList();
    }

    private sealed class TestStdio : IDisposable
    {
        private readonly BlockingCollection<string> _input = new();
        private readonly BlockingCollection<string> _output = new();
        private readonly McpStdioServer _server;
        private readonly Task _run;
        private int _requestId;

        public TestStdio(FakeBridge bridge, JArray commands)
        {
            var session = new BridgeSession(new BridgeDiscovery(bridge.Port, "token", 42), alive: true);
            var catalog = new BridgeSessionCatalog(null, null, () => new[] { session });
            _server = new McpStdioServer(catalog, new QueueReader(_input), new QueueWriter(_output), new StringWriter(), 25);
            _run = Task.Run(_server.Run);
        }

        public void Send(JObject request) => _input.Add(request.ToString(Newtonsoft.Json.Formatting.None));

        public async Task<JObject> Call(string method, JObject? parameters = null)
        {
            var id = Interlocked.Increment(ref _requestId);
            var request = new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method };
            if (parameters is not null) request["params"] = parameters;
            Send(request);
            while (true)
            {
                var next = await Next();
                if (next["id"]?.Value<int>() == id) return next;
            }
        }

        public async Task<JObject> Request(JObject request)
        {
            Send(request);
            while (true)
            {
                var next = await Next();
                if (next["id"] is not null) return next;
            }
        }

        public async Task WaitForNotification()
        {
            while (true)
            {
                var next = await Next();
                if (next["method"]?.Value<string>() == "notifications/tools/list_changed") return;
            }
        }

        private async Task<JObject> Next()
        {
            if (!_output.TryTake(out var line, TimeSpan.FromSeconds(5)))
                throw new TimeoutException("The stdio server did not produce the expected output.");
            return JObject.Parse(line);
        }

        public void Dispose()
        {
            _input.CompleteAdding();
            try { _run.Wait(TimeSpan.FromSeconds(5)); } catch { }
            _server.Dispose();
            _input.Dispose();
            _output.Dispose();
        }
    }

    private sealed class QueueReader : TextReader
    {
        private readonly BlockingCollection<string> _lines;
        public QueueReader(BlockingCollection<string> lines) => _lines = lines;

        public override string? ReadLine()
        {
            try { return _lines.Take(); }
            catch (InvalidOperationException) { return null; }
        }
    }

    private sealed class QueueWriter : TextWriter
    {
        private readonly BlockingCollection<string> _lines;
        public QueueWriter(BlockingCollection<string> lines) => _lines = lines;
        public override Encoding Encoding => Encoding.UTF8;
        public override void WriteLine(string? value) => _lines.Add(value ?? string.Empty);
        public override void Write(char value) => throw new NotSupportedException();
    }

    private sealed class FakeBridge : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private readonly List<JObject> _requests = new();
        private readonly List<string> _methods = new();

        public FakeBridge()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _loop = Task.Run(AcceptLoop);
        }

        public int Port { get; }
        public bool CodeEnabled { get; set; }
        public string DocumentId { get; set; } = "document-a";
        public JArray Commands { get; } = new();
        public string[] Methods { get { lock (_requests) return _methods.ToArray(); } }
        public JObject[] Requests { get { lock (_requests) return _requests.ToArray(); } }

        private async Task AcceptLoop()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
                catch (OperationCanceledException) { return; }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) { if (_stop.IsCancellationRequested) return; continue; }

                _ = Task.Run(() => Serve(client));
            }
        }

        private void Serve(TcpClient client)
        {
            try
            {
                using (client)
                {
                    var stream = client.GetStream();
                    var framer = new BridgeMessageFramer();
                    var buffer = new byte[4096];
                    while (!_stop.IsCancellationRequested)
                    {
                        while (framer.TryDequeue(out var payload))
                        {
                            var request = JObject.Parse(payload!);
                            var response = Handle(request);
                            var bytes = Encoding.UTF8.GetBytes(response.ToString(Newtonsoft.Json.Formatting.None));
                            stream.Write(bytes, 0, bytes.Length);
                            stream.Flush();
                            return;
                        }

                        var read = stream.Read(buffer, 0, buffer.Length);
                        if (read <= 0) return;
                        framer.Append(buffer, read);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
            {
                // The client closing the short-lived connection ends this handler.
            }
        }

        private JObject Handle(JObject request)
        {
            var method = request["method"]?.Value<string>() ?? string.Empty;
            lock (_requests)
            {
                _requests.Add((JObject)request.DeepClone());
                _methods.Add(method);
            }

            JToken result;
            switch (method)
            {
                case "bridge_status":
                    result = new JObject
                    {
                        ["documentId"] = DocumentId,
                        ["documentTitle"] = "Test model",
                        ["language"] = "en",
                        ["revitVersion"] = "24.0",
                        ["apiAssemblies"] = new JArray()
                    };
                    break;
                case "list_commands":
                    lock (_requests) result = Commands.DeepClone();
                    break;
                case "bridge_capabilities":
                    result = new JObject { ["codeExecution"] = CodeEnabled };
                    break;
                default:
                    result = new JObject
                    {
                        ["ok"] = true,
                        ["data"] = new JObject { ["echo"] = request["params"]?.DeepClone() ?? new JObject() }
                    };
                    break;
            }

            return new JObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = request["id"]?.DeepClone(),
                ["result"] = result
            };
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
            try { _loop.Wait(TimeSpan.FromSeconds(2)); } catch { }
            _stop.Dispose();
        }
    }
}
