using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     The commands exposed as MCP tools, keyed by their JSON-RPC method name. Built once from
///     <see cref="McpCommandFactory" /> on the Revit thread; read-only flags come from the commands
///     themselves and descriptions from <see cref="McpToolCatalog" />, resolved for the Revit
///     interface language. The skills registered by the plugin modules join the same surface while
///     the user allows them.
/// </summary>
public sealed class McpCommandRegistry
{
    private readonly Dictionary<string, IRevitMcpCommand> _commands;
    private readonly McpSkillCommands? _skills;
    private readonly OperationMcpCommands? _operations;

    /// <summary>Creates the registry from the given commands; a duplicate name is a startup error.</summary>
    /// <param name="commands">The bridge commands, one per MCP tool.</param>
    /// <param name="isRussian">Whether Revit runs with the Russian interface.</param>
    /// <param name="skills">The plugin skills exposed as extra tools, when any module registers them.</param>
    /// <param name="operations">The dynamically exposed typed operations, when the platform registry has any.</param>
    public McpCommandRegistry(
        IEnumerable<IRevitMcpCommand> commands,
        bool isRussian,
        McpSkillCommands? skills = null,
        OperationMcpCommands? operations = null)
    {
        if (commands is null) throw new ArgumentNullException(nameof(commands));

        IsRussian = isRussian;
        _skills = skills;
        _operations = operations;
        _commands = new Dictionary<string, IRevitMcpCommand>(StringComparer.OrdinalIgnoreCase);
        foreach (var command in commands)
        {
            if (command is null) continue;
            if (_commands.ContainsKey(command.CommandName))
                throw new InvalidOperationException($"MCP command '{command.CommandName}' is registered twice.");

            _commands[command.CommandName] = command;
        }

        // A command without tool metadata (or a catalogued tool without a command) breaks the module
        // start: tools/list must never advertise a tool the bridge cannot describe or execute.
        McpToolCatalog.EnsureComplete(_commands.Keys);
    }

    /// <summary>Whether Revit runs with the Russian interface; tool texts follow it.</summary>
    public bool IsRussian { get; }

    /// <summary>The registered commands, ordered by name.</summary>
    public IReadOnlyList<IRevitMcpCommand> Commands
        => _commands.Values.OrderBy(command => command.CommandName, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Looks a command up by its tool name; allowed skills are searched after the commands.</summary>
    public bool TryGet(string? commandName, out IRevitMcpCommand? command)
    {
        if (string.IsNullOrWhiteSpace(commandName))
        {
            command = null;
            return false;
        }

        if (_commands.TryGetValue(commandName!, out command)) return true;
        if (_skills is not null && _skills.TryGet(commandName, out command)) return true;
        if (_operations is not null && _operations.TryGet(commandName, out command)) return true;

        command = null;
        return false;
    }

    /// <summary>
    ///     The tool metadata of a name: the catalogue entry for a ported command, the declared
    ///     arguments for a plugin skill. Used by <c>tools/list</c> and by request validation.
    /// </summary>
    /// <param name="commandName">The tool name from the request.</param>
    /// <param name="definition">The metadata, or <see langword="null" /> when the name is unknown.</param>
    public bool TryGetDefinition(string? commandName, out McpToolDefinition? definition)
    {
        if (McpToolCatalog.TryGet(commandName, out definition)) return true;
        if (_skills is not null && _skills.TryGetDefinition(commandName, out definition)) return true;
        if (_operations is not null && _operations.TryGetDefinition(commandName, out definition)) return true;

        definition = null;
        return false;
    }

    /// <summary>The descriptors shown by <c>list_commands</c> and in the plugin window.</summary>
    /// <param name="includeSkills">
    ///     Whether the allowed plugin skills are appended. The agent's <c>list_commands</c> needs them;
    ///     the window's «Команды» tab shows them on their own «Навыки» tab instead.
    /// </param>
    public IReadOnlyList<McpCommandDescriptor> Descriptors(bool includeSkills = true)
    {
        var descriptors = Commands
            .Select(command => new McpCommandDescriptor(
                command.CommandName,
                McpToolCatalog.Describe(command.CommandName, IsRussian),
                command.IsReadOnly,
                (command as IMcpRiskLevelCommand)?.RiskLevel))
            .ToList();

        if (includeSkills && _skills is not null) descriptors.AddRange(_skills.Descriptors());
        if (_operations is not null) descriptors.AddRange(_operations.Descriptors());

        return descriptors;
    }

    /// <summary>Resolves a dynamic operation tool name to its canonical bridge name.</summary>
    public bool TryResolveOperationToolName(string? toolName, out string? canonicalName)
    {
        canonicalName = null;
        return _operations is not null && _operations.TryResolve(toolName, out canonicalName);
    }
}
