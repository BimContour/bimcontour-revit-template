using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Server;

/// <summary>
///     The MCP side of the server: reads newline-delimited JSON-RPC from stdin, exposes the bridge
///     commands as tools and forwards tool calls to Revit. Only <c>initialize</c>, <c>ping</c>,
///     <c>tools/list</c> and <c>tools/call</c> are implemented — the surface an AI client needs.
/// </summary>
/// <remarks>
///     The tool surface changes while the client is connected: the user allows or revokes a plugin
///     skill in the Revit window. A background poll compares the bridge catalogue with the last one it
///     reported and sends <c>notifications/tools/list_changed</c>, so the client refreshes its tools
///     without reconnecting.
/// </remarks>
internal sealed class McpStdioServer : IDisposable
{
    private const string ServerName = "bimcontour-revit";
    private const string FallbackProtocolVersion = "2024-11-05";
    private const int ToolWatchPeriodMilliseconds = 15_000;

    private static readonly string ServerVersion =
        typeof(McpStdioServer).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    private readonly BridgeSessionCatalog _sessions;
    private readonly IReadOnlyCollection<string>? _enabledProfiles;

    private readonly object _outputGate = new();
    private readonly object _catalogGate = new();
    private readonly Timer _toolWatch;

    private string? _toolFingerprint;
    private int _polling;
    private bool? _languageIsRussian;
    private string? _languageSessionId;

    public McpStdioServer(BridgeSessionCatalog sessions)
    {
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));

        // The tool profile narrows the ported command-kernel surface (BIMCONTOUR_MCP_PROFILE, with
        // REVIT_MCP_PROFILE accepted for clients configured for the upstream server). The bridge's own
        // tools and plugin skills stay visible: a profile never hides the existing integration.
        var profileList = Environment.GetEnvironmentVariable("BIMCONTOUR_MCP_PROFILE");
        if (string.IsNullOrWhiteSpace(profileList))
            profileList = Environment.GetEnvironmentVariable("REVIT_MCP_PROFILE");
        _enabledProfiles = PortedToolProfiles.ResolveEnabled(profileList);

        _toolWatch = new Timer(_ => PollToolCatalog(), null, ToolWatchPeriodMilliseconds, ToolWatchPeriodMilliseconds);
    }

    /// <summary>Runs the read-eval-respond loop until stdin closes.</summary>
    public void Run()
    {
        string? line;
        while ((line = Console.In.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            var response = HandleLine(line);
            if (response is not null) WriteLine(response.ToString(Formatting.None));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _toolWatch.Dispose();
    }

    private void WriteLine(string line)
    {
        lock (_outputGate)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }
    }

    private JObject? HandleLine(string line)
    {
        JObject request;
        try
        {
            request = JObject.Parse(line);
        }
        catch (JsonException)
        {
            return Error(null, -32700, "Parse error.");
        }

        var id = request["id"];
        var method = request["method"]?.Value<string>();

        // Notifications carry no id; the server has no subscriptions, so they are simply ignored.
        if (id is null) return null;
        if (string.IsNullOrWhiteSpace(method)) return Error(id, -32600, "Missing method.");

        try
        {
            switch (method)
            {
                case "initialize":
                    return Result(id, Initialize(request["params"] as JObject));
                case "ping":
                    return Result(id, new JObject());
                case "tools/list":
                    return Result(id, ListTools());
                case "tools/call":
                    return Result(id, CallTool(request["params"] as JObject));
                default:
                    return Error(id, -32601, $"Method '{method}' is not supported.");
            }
        }
        catch (BridgeException exception)
        {
            return Error(id, -32000, exception.Message);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("BimContour.Revit.Mcp.Server: " + exception);
            return Error(id, -32603, exception.Message);
        }
    }

    private JObject Initialize(JObject? parameters)
    {
        var requested = parameters?["protocolVersion"]?.Value<string>();
        var isRussian = ResolveIsRussian();

        return new JObject
        {
            ["protocolVersion"] = string.IsNullOrWhiteSpace(requested) ? FallbackProtocolVersion : requested,
            ["capabilities"] = new JObject
            {
                // The user can allow or revoke skills while the client is connected; the poll below
                // sends notifications/tools/list_changed, so the client refreshes its tool list.
                ["tools"] = new JObject { ["listChanged"] = true }
            },
            ["serverInfo"] = new JObject
            {
                ["name"] = ServerName,
                ["version"] = ServerVersion
            },
            ["instructions"] = Instructions(isRussian)
        };
    }

    /// <summary>The rules an AI client should follow for this session.</summary>
    /// <param name="isRussian">Whether the bridge reports a Russian Revit session.</param>
    private static string Instructions(bool isRussian)
        => isRussian
            ? "Мост BimContour: сначала вызовите list_commands и работайте с инструментами этой сессии. "
              + "Инструменты, отключённые пользователем, в списке отсутствуют; по умолчанию включён режим силы (все команды и send_code). "
              + "Если открыто несколько Revit, list_bridges покажет окна, а select_bridge выберет нужное. "
              + "Если для сценария есть рецепт (revit_recipe_*), вызывайте его вместо длинной цепочки инструментов. "
              + "Изменяющие команды выполняются сразу, если разрешены на вкладке «Команды» окна плагина. "
              + "Ответ «мост занят» означает, что идёт другая операция, — повторите запрос позже. "
              + "Аргументы передавайте в точном соответствии со схемой инструмента (inputSchema), "
              + "вложенные модели — под объявленным именем (data, dimensions)."
            : "BimContour bridge: call list_commands first and use the tools of this session. "
              + "Tools disabled by the user are absent from the list; the default is the power mode (all commands and send_code). "
              + "With several Revit windows open, list_bridges shows them and select_bridge picks one. "
              + "If a recipe (revit_recipe_*) covers the scenario, call it instead of a long chain of tools. "
              + "Modifying commands run immediately when allowed on the Commands tab of the plugin window. "
              + "A «bridge is busy» answer means another operation is running — retry later. "
              + "Pass arguments exactly as the tool's inputSchema declares them, and nested models under "
              + "the declared name (data, dimensions).";

    private JObject ListTools()
    {
        var bridge = _sessions.Selected;
        var isRussian = ResolveIsRussian();
        JArray? bridgeCommands = null;
        var fingerprint = new StringBuilder();

        if (bridge is not null)
        {
            try
            {
                if (bridge.Send(McpToolCatalog.ListCommandsTool, null) is JArray commands)
                {
                    bridgeCommands = commands;

                    foreach (var item in commands)
                    {
                        var commandName = item["name"]?.Value<string>();
                        if (string.IsNullOrWhiteSpace(commandName)) continue;

                        var readOnly = item["readOnly"]?.Value<bool>() ?? false;
                        fingerprint.Append(commandName).Append(readOnly ? "|r;" : "|w;");
                    }
                }
            }
            catch (BridgeException exception)
            {
                // Revit is not running: the built-in tools still let the client diagnose the connection.
                Console.Error.WriteLine("BimContour.Revit.Mcp.Server: command discovery failed: " + exception.Message);
            }
        }

        var tools = McpToolListBuilder.Build(bridgeCommands, isRussian);
        if (_enabledProfiles is not null)
        {
            var filtered = new JArray();
            foreach (var tool in tools)
            {
                var name = tool?["name"]?.Value<string>();
                if (tool is not null && PortedToolProfiles.AllowsTool(name, _enabledProfiles))
                    filtered.Add(tool);
            }

            tools = filtered;
        }

        if (fingerprint.Length > 0) RememberToolFingerprint(fingerprint.ToString());

        return new JObject { ["tools"] = tools };
    }

    /// <summary>Whether the selected bridge reports a Russian Revit session; English stands while none is selected.</summary>
    private bool ResolveIsRussian()
    {
        var bridge = _sessions.Selected;
        if (bridge is null) return false;

        var sessionId = _sessions.SelectedId;
        if (!string.Equals(_languageSessionId, sessionId, StringComparison.Ordinal))
        {
            _languageSessionId = sessionId;
            _languageIsRussian = null;
        }

        _languageIsRussian ??= QueryBridgeLanguage(bridge);
        return _languageIsRussian ?? false;
    }

    private static bool? QueryBridgeLanguage(BridgeClient bridge)
    {
        try
        {
            if (bridge.Send(McpToolCatalog.BridgeStatusTool, null) is JObject status)
                return string.Equals(status["language"]?.Value<string>(), "ru", StringComparison.OrdinalIgnoreCase);
        }
        catch (BridgeException)
        {
            // The next tools/list retries: the language is unknown while Revit is closed.
        }

        return null;
    }

    private void ResetSelectedSessionState()
    {
        _languageSessionId = null;
        _languageIsRussian = null;
        lock (_catalogGate) _toolFingerprint = null;
    }

    private void PollToolCatalog()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;

        var bridge = _sessions.Selected;
        if (bridge is null)
        {
            Interlocked.Exchange(ref _polling, 0);
            return;
        }

        try
        {
            string? fingerprint;
            try
            {
                if (bridge.Send(McpToolCatalog.ListCommandsTool, null) is not JArray commands) return;

                var builder = new StringBuilder();
                foreach (var item in commands)
                {
                    var name = item["name"]?.Value<string>();
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    var readOnly = item["readOnly"]?.Value<bool>() ?? false;
                    builder.Append(name).Append(readOnly ? "|r;" : "|w;");
                }

                fingerprint = builder.ToString();
            }
            catch (BridgeException)
            {
                // Revit is closed or restarting; the next poll retries.
                return;
            }

            bool changed;
            lock (_catalogGate)
            {
                changed = _toolFingerprint is not null
                          && !string.Equals(_toolFingerprint, fingerprint, StringComparison.Ordinal);
                _toolFingerprint = fingerprint;
            }

            if (!changed) return;

            WriteLine(new JObject
            {
                ["jsonrpc"] = "2.0",
                ["method"] = "notifications/tools/list_changed"
            }.ToString(Formatting.None));
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("BimContour.Revit.Mcp.Server: tool list poll failed: " + exception.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    private void RememberToolFingerprint(string fingerprint)
    {
        lock (_catalogGate) _toolFingerprint = fingerprint;
    }

    private JObject CallTool(JObject? parameters)
    {
        var name = parameters?["name"]?.Value<string>();
        var arguments = parameters?["arguments"] as JObject ?? new JObject();

        if (string.IsNullOrWhiteSpace(name))
            return ToolError("Missing tool name.");

        if (string.Equals(name, McpToolCatalog.ListBridgesTool, StringComparison.OrdinalIgnoreCase))
            return ListBridges();

        if (string.Equals(name, McpToolCatalog.SelectBridgeTool, StringComparison.OrdinalIgnoreCase))
            return SelectBridge(arguments);

        if (string.Equals(name, McpToolCatalog.SendCodeTool, StringComparison.OrdinalIgnoreCase))
            return SendCode(arguments);

        var bridge = _sessions.Selected;
        if (bridge is null)
            return ToolError(
                "No Revit session is selected. Call list_bridges to see the open Revit windows, then select_bridge; "
                + "if no session is listed, make sure the Revit MCP bridge is running.");

        try
        {
            JToken result;
            if (string.Equals(name, "invoke_command", StringComparison.OrdinalIgnoreCase))
            {
                var commandName = arguments["commandName"]?.Value<string>();
                if (string.IsNullOrWhiteSpace(commandName))
                    return ToolError("invoke_command requires 'commandName'.");

                // Forward dryRun and approvalToken too: the bridge applies the ported kernel's real
                // dry-run/approval policy to the target command, not an argument-only estimate.
                result = bridge.Send("invoke_command", arguments);
            }
            else
            {
                result = bridge.Send(name!, arguments);
            }

            return ToolResult(result);
        }
        catch (BridgeException exception)
        {
            return ToolError(exception.Message);
        }
    }

    private JObject SendCode(JObject arguments)
    {
        var bridge = _sessions.Selected;
        if (bridge is null)
            return ToolError(
                "No Revit session is selected. Call list_bridges to see the open Revit windows, then select_bridge.");

        var code = arguments["code"]?.Value<string>();
        if (string.IsNullOrWhiteSpace(code))
            return ToolError(
                "send_code requires 'code' — the body of Execute(Document document, object[] parameters) that returns a string.");

        JObject status;
        try
        {
            status = bridge.Send(McpToolCatalog.BridgeStatusTool, null) as JObject ?? new JObject();
        }
        catch (BridgeException exception)
        {
            return ToolError(exception.Message);
        }

        var apiAssemblies = (status["apiAssemblies"] as JArray)?
            .Values<string>()
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path!)
            .ToList() ?? new List<string>();

        if (apiAssemblies.Count == 0)
            return ToolError(
                "The bridge did not report the Revit API assembly paths. Update the plugin and the MCP server to matching versions.");

        var (assembly, compileError) = ScriptCompiler.Compile(code!, apiAssemblies);
        if (assembly is null)
            return ToolError("Script compilation failed:" + Environment.NewLine + compileError);

        try
        {
            var result = bridge.Send("execute_assembly", new JObject
            {
                ["assembly"] = Convert.ToBase64String(assembly),
                ["type"] = "McpScript.Script",
                ["method"] = "Execute",
                ["parameters"] = arguments["parameters"] as JArray ?? new JArray()
            });

            return ToolResult(result);
        }
        catch (BridgeException exception)
        {
            return ToolError(exception.Message);
        }
    }

    private JObject ListBridges()
    {
        _sessions.Refresh();

        var sessions = new JArray();
        foreach (var session in _sessions.Sessions)
        {
            sessions.Add(new JObject
            {
                ["id"] = session.Id,
                ["pid"] = session.Discovery.ProcessId,
                ["port"] = session.Discovery.Port,
                ["revitVersion"] = session.Discovery.RevitVersion,
                ["document"] = session.Discovery.DocumentTitle,
                ["startedAt"] = session.Discovery.StartedAt.ToString("O", CultureInfo.InvariantCulture),
                ["isAlive"] = session.IsAlive,
                ["isSelected"] = string.Equals(session.Id, _sessions.SelectedId, StringComparison.OrdinalIgnoreCase)
            });
        }

        return ToolResult(new JObject
        {
            ["sessions"] = sessions,
            ["selectedId"] = _sessions.SelectedId,
            ["explicitPort"] = _sessions.IsExplicit
        });
    }

    private JObject SelectBridge(JObject arguments)
    {
        var selector = arguments["bridge"]?.Value<string>();
        if (string.IsNullOrWhiteSpace(selector))
            return ToolError("select_bridge requires 'bridge' (session id, Revit pid or latest).");

        _sessions.Refresh();
        if (!_sessions.TrySelect(selector, out var error))
            return ToolError(error ?? "The session was not found.");

        ResetSelectedSessionState();

        var payload = new JObject { ["selectedId"] = _sessions.SelectedId };
        var bridge = _sessions.Selected;
        if (bridge is not null)
        {
            try
            {
                if (bridge.Send(McpToolCatalog.BridgeStatusTool, null) is JObject status)
                {
                    payload["revitVersion"] = status["revitVersion"]?.DeepClone();
                    payload["language"] = status["language"]?.DeepClone();
                }
            }
            catch (BridgeException)
            {
                // The session is known but not answering yet; the next call reports the details.
            }
        }

        // The tool texts follow the session language and the command set may differ between windows.
        NotifyToolListChanged();
        return ToolResult(payload);
    }

    private JObject ToolResult(JToken result)
    {
        // The command kernel's get_view_image returns imageBase64 inside the data envelope. MCP clients
        // consume an image as its own content block, not as a giant base64 string in a text block.
        if (result is JObject envelope
            && envelope["ok"]?.Type == JTokenType.Boolean
            && envelope["ok"]!.Value<bool>()
            && envelope["data"] is JObject imageData
            && imageData["imageBase64"]?.Type == JTokenType.String)
        {
            var metadata = (JObject)imageData.DeepClone();
            var base64 = metadata["imageBase64"]!.Value<string>();
            metadata.Remove("imageBase64");

            var metadataEnvelope = (JObject)envelope.DeepClone();
            metadataEnvelope["data"] = metadata;

            return new JObject
            {
                ["content"] = new JArray
                {
                    new JObject
                    {
                        ["type"] = "image",
                        ["data"] = base64,
                        ["mimeType"] = imageData["mimeType"]?.Value<string>() ?? "image/png"
                    },
                    new JObject
                    {
                        ["type"] = "text",
                        ["text"] = metadataEnvelope.ToString(Formatting.Indented)
                    }
                },
                ["isError"] = false
            };
        }

        var text = result.Type == JTokenType.String
            ? result.Value<string>() ?? string.Empty
            : result.ToString(Formatting.Indented);

        // The command kernel ported from KenLP/RevitMCPServer answers with { ok, data | error };
        // a failed envelope is a failed tool call, not a successful call that happens to carry ok=false.
        var isError = result.Type == JTokenType.Object
                      && result["ok"]?.Type == JTokenType.Boolean
                      && result["ok"]!.Value<bool>() == false;

        var response = new JObject
        {
            ["content"] = new JArray
            {
                new JObject { ["type"] = "text", ["text"] = text }
            },
            ["isError"] = isError
        };

        // structuredContent is a JSON object by protocol; array results (list_commands, table dumps)
        // stay in the text block, which the client parses without schema validation.
        if (result.Type == JTokenType.Object)
            response["structuredContent"] = result.DeepClone();

        return response;
    }

    private void NotifyToolListChanged()
        => WriteLine(new JObject
        {
            ["jsonrpc"] = "2.0",
            ["method"] = "notifications/tools/list_changed"
        }.ToString(Formatting.None));

    private static JObject ToolError(string message)
        => new()
        {
            ["content"] = new JArray
            {
                new JObject { ["type"] = "text", ["text"] = message }
            },
            ["isError"] = true
        };

    private static JObject Result(JToken id, JToken result)
        => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result
        };

    private static JObject Error(JToken? id, int code, string message)
        => new()
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id ?? JValue.CreateNull(),
            ["error"] = new JObject
            {
                ["code"] = code,
                ["message"] = message
            }
        };
}
