using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Operations.Core;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>Marker for bridge commands backed by the typed operation dispatcher.</summary>
public interface IOperationMcpCommand : IRevitMcpCommand
{
}

/// <summary>
///     Dynamic MCP tool surface of explicitly exposed operations. Unlike the static catalog this
///     provider reads the shared registry on every request, so a module loaded or hot-reloaded
///     after the MCP bridge adds, replaces or removes its tools without a restart.
/// </summary>
public sealed class OperationMcpCommands
{
    private readonly OperationRegistry _operations;
    private readonly OperationMcpExecutor _executor;
    private readonly Func<string, bool> _isEnabled;

    public OperationMcpCommands(
        OperationRegistry operations,
        OperationMcpExecutor executor,
        Func<string, bool> isEnabled)
    {
        _operations = operations ?? throw new ArgumentNullException(nameof(operations));
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _isEnabled = isEnabled ?? throw new ArgumentNullException(nameof(isEnabled));
    }

    /// <summary>Whether a name belongs to an exposed operation, enabled or not.</summary>
    public bool IsOperationTool(string? name) => _operations.TryGetMcpTool(name, out _);

    /// <summary>Resolves a case-insensitive operation tool name to its canonical form.</summary>
    public bool TryResolve(string? name, out string? canonical)
    {
        canonical = null;
        if (!_operations.TryGetMcpTool(name, out var registration) || registration is null) return false;
        canonical = registration.McpToolName;
        return true;
    }

    /// <summary>Whether this exposed operation is allowed by the current user profile/permission.</summary>
    public bool IsEnabled(string? name)
    {
        if (!_operations.TryGetMcpTool(name, out var registration) || registration is null) return false;
        return _isEnabled(registration.McpToolName);
    }

    /// <summary>All exposed operations for the user's Commands tab, enabled or not.</summary>
    public IReadOnlyList<McpCommandDescriptor> Descriptors()
        => _operations.ExposedToMcp()
            .Select(registration => new McpCommandDescriptor(
                registration.McpToolName,
                registration.Metadata.Description,
                registration.Metadata.Kind == OperationKind.ReadOnly))
            .ToList();

    /// <summary>Returns a callable adapter only when the operation is exposed and currently enabled.</summary>
    public bool TryGet(string? toolName, out IRevitMcpCommand? command)
    {
        command = null;
        if (!_operations.TryGetMcpTool(toolName, out var registration) || registration is null) return false;
        if (!_isEnabled(registration.McpToolName)) return false;
        command = new OperationMcpCommand(registration.McpToolName, _executor);
        return true;
    }

    /// <summary>Metadata for tools/list: the schema is derived from the typed operation registration.</summary>
    public bool TryGetDefinition(string? toolName, out McpToolDefinition? definition)
    {
        definition = null;
        if (!_operations.TryGetMcpTool(toolName, out var registration) || registration is null) return false;
        var tool = OperationMcpCatalog.CreateTool(registration);
        var schema = JObject.Parse(tool.InputSchema.ToJsonString());
        definition = new McpToolDefinition(
            tool.Name,
            tool.ReadOnly,
            new ToolText(tool.Description, tool.Description),
            schema);
        return true;
    }

    private sealed class OperationMcpCommand : IOperationMcpCommand
    {
        private readonly OperationMcpExecutor _executor;

        public OperationMcpCommand(string commandName, OperationMcpExecutor executor)
        {
            CommandName = commandName;
            _executor = executor;
        }

        public string CommandName { get; }
        public bool IsReadOnly => _executor.IsReadOnly(CommandName);
        public bool IsBusy => _executor.IsBusy;

        public object Execute(JObject parameters, string requestId)
            => _executor.Invoke(CommandName, parameters ?? new JObject(), requestId);
    }
}
