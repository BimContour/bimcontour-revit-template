using System;
using System.Linq;
using System.Text;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Server;

/// <summary>
///     Entry point of the stdio MCP server. The process speaks Model Context Protocol on stdin/stdout
///     and forwards tool calls to the BimContour bridge in Revit over TCP; every diagnostic goes to
///     stderr, because stdout carries the protocol and one stray line breaks the client session.
/// </summary>
/// <remarks>
///     Every running Revit publishes its own discovery record under
///     <c>%LOCALAPPDATA%\BimContour\bridges</c>, so several Revit windows are reachable at once. With
///     one live session the server selects it automatically; with several the agent lists and selects
///     them (`list_bridges` / `select_bridge`), and <c>--bridge</c> pins one from the client
///     configuration. An explicit <c>--port</c> or <c>BIMCONTOUR_MCP_PORT</c> still wins for a
///     hand-started client.
/// </remarks>
internal static class Program
{
    private const int DefaultPort = 8080;

    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Console.InputEncoding = new UTF8Encoding(false);
        }
        catch (Exception)
        {
            // A redirected console may refuse an encoding change; the protocol still works in ASCII.
        }

        var (explicitPort, invalidPort) = ResolveExplicitPort(args);
        if (invalidPort)
        {
            Console.Error.WriteLine("BimContour.Revit.Mcp.Server: --port expects a number from 1 to 65535.");
            return 2;
        }

        var selector = ResolveSelector(args);

        BridgeClient? explicitClient = null;
        if (explicitPort is int port) explicitClient = new BridgeClient(port, ResolveTokenForPort(port));

        var catalog = new BridgeSessionCatalog(explicitClient, selector);

        var target = catalog.Selected is null
            ? "no session selected (call list_bridges)"
            : catalog.IsExplicit
                ? "explicit port"
                : "session " + catalog.SelectedId;

        Console.Error.WriteLine(
            $"BimContour.Revit.Mcp.Server: {catalog.Sessions.Count} bridge session(s) discovered; targeting {target}.");

        using var server = new McpStdioServer(catalog);
        server.Run();
        return 0;
    }

    private static string? ResolveTokenForPort(int port)
    {
        var session = BridgeDiscovery.LoadSessions().FirstOrDefault(discovery => discovery.Port == port);
        if (session is not null) return session.Token;

        var legacy = BridgeDiscovery.TryLoad(BridgeDiscovery.DefaultPath);
        return legacy is not null && legacy.Port == port ? legacy.Token : null;
    }

    private static string? ResolveSelector(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--bridge", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                return args[i + 1];

            if (args[i].StartsWith("--bridge=", StringComparison.OrdinalIgnoreCase))
                return args[i].Substring("--bridge=".Length);
        }

        return null;
    }

    private static (int? Port, bool Invalid) ResolveExplicitPort(string[] args)
    {
        var value = Environment.GetEnvironmentVariable("BIMCONTOUR_MCP_PORT");

        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                value = args[i + 1];
                i++;
            }
            else if (args[i].StartsWith("--port=", StringComparison.OrdinalIgnoreCase))
            {
                value = args[i].Substring("--port=".Length);
            }
        }

        if (string.IsNullOrWhiteSpace(value)) return (null, false);

        return int.TryParse(value, out var port) && port >= 1 && port <= 65535
            ? (port, false)
            : (null, true);
    }
}
