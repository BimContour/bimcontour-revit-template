using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Mcp.Ported;
using BimContour.Revit.Mcp.Ported.Commands;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StjJsonObject = System.Text.Json.Nodes.JsonObject;
using StjNode = System.Text.Json.Nodes.JsonNode;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     The tools of the command kernel ported from KenLP/RevitMCPServer as bridge commands. Each
///     adapter forwards its call to the shared <see cref="PortedCommandExecutor" />, which owns the
///     dispatcher's transaction, dry-run, approval, read-back and audit policy.
/// </summary>
public sealed class PortedMcpCommand : IRevitMcpCommand, IMcpRiskLevelCommand
{
    private readonly PortedCommandExecutor _executor;
    private readonly string _commandName;

    /// <summary>Creates the adapter of one ported tool.</summary>
    /// <param name="toolName">The tool name, such as <c>revit_set_parameter</c>.</param>
    /// <param name="commandName">The ported command name, such as <c>set_parameter</c>.</param>
    /// <param name="readOnly">The declared read-only hint of the tool.</param>
    /// <param name="riskLevel">The risk level of the ported command.</param>
    /// <param name="executor">The shared kernel executor.</param>
    public PortedMcpCommand(
        string toolName,
        string commandName,
        bool readOnly,
        string riskLevel,
        PortedCommandExecutor executor)
    {
        CommandName = toolName ?? throw new ArgumentNullException(nameof(toolName));
        _commandName = commandName ?? throw new ArgumentNullException(nameof(commandName));
        IsReadOnly = readOnly;
        RiskLevel = riskLevel ?? throw new ArgumentNullException(nameof(riskLevel));
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
    }

    /// <inheritdoc />
    public string CommandName { get; }

    /// <inheritdoc />
    public bool IsReadOnly { get; }

    /// <inheritdoc />
    public string RiskLevel { get; }

    /// <inheritdoc />
    public bool IsBusy => _executor.IsBusy;

    /// <inheritdoc />
    public object Execute(JObject parameters, string requestId)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var dryRun = parameters["dryRun"]?.Value<bool>() == true;
        var approvalToken = parameters["approvalToken"]?.Value<string>();

        // The upstream MCP server strips both transport-only fields before calling the add-in; the
        // commands themselves never see them.
        var arguments = (JObject)parameters.DeepClone();
        arguments.Remove("dryRun");
        arguments.Remove("approvalToken");

        var result = _executor.Execute(
            _commandName,
            Convert(arguments),
            dryRun,
            approvalToken);
        return Convert(result);
    }

    private static StjJsonObject Convert(JObject value)
        => StjNode.Parse(value.ToString(Formatting.None)) as StjJsonObject ?? new StjJsonObject();

    private static JObject Convert(StjJsonObject value)
        => JObject.Parse(value.ToJsonString());
}

/// <summary>
///     The <c>revit_batch</c> tool: several ported commands in one Revit transaction. The dispatcher
///     validates the step kinds and rolls the whole batch back on the first failure when
///     <c>stopOnError</c> is set (the default).
/// </summary>
public sealed class PortedBatchCommand : IRevitMcpCommand, IMcpRiskLevelCommand
{
    private readonly PortedCommandExecutor _executor;
    private readonly Func<string, bool>? _isKernelToolEnabled;

    /// <summary>Creates the batch adapter.</summary>
    /// <param name="readOnly">The declared read-only hint (the batch is a write surface).</param>
    /// <param name="riskLevel">The risk level of the batch surface.</param>
    /// <param name="executor">The shared kernel executor.</param>
    /// <param name="isKernelToolEnabled">
    ///     The user's per-tool permission for a kernel command; a disabled step makes the whole batch
    ///     fail before anything runs, so the batch cannot bypass a switched-off tool.
    /// </param>
    public PortedBatchCommand(
        bool readOnly,
        string riskLevel,
        PortedCommandExecutor executor,
        Func<string, bool>? isKernelToolEnabled = null)
    {
        IsReadOnly = readOnly;
        RiskLevel = riskLevel ?? throw new ArgumentNullException(nameof(riskLevel));
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _isKernelToolEnabled = isKernelToolEnabled;
    }

    /// <inheritdoc />
    public string CommandName => "revit_batch";

    /// <inheritdoc />
    public bool IsReadOnly { get; }

    /// <inheritdoc />
    public string RiskLevel { get; }

    /// <inheritdoc />
    public bool IsBusy => _executor.IsBusy;

    /// <inheritdoc />
    public object Execute(JObject parameters, string requestId)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var dryRun = parameters["dryRun"]?.Value<bool>() == true;
        var approvalToken = parameters["approvalToken"]?.Value<string>();
        var stopOnError = parameters["stopOnError"]?.Value<bool>() ?? true;

        if (parameters["steps"] is not JArray steps || steps.Count == 0)
            throw new ArgumentException("revit_batch requires a non-empty 'steps' array.", nameof(parameters));

        var batch = new List<BatchStep>(steps.Count);
        foreach (var token in steps)
        {
            if (token is not JObject step)
                throw new ArgumentException("Every revit_batch step must be an object.", nameof(parameters));

            var command = step["command"]?.Value<string>();
            if (string.IsNullOrWhiteSpace(command))
                throw new ArgumentException("Every revit_batch step needs a 'command' name.", nameof(parameters));

            // Check the name the agent wrote before stripping the prefix: revit_get_version is an
            // MCP tool name whose kernel command is get_revit_version.
            if (_isKernelToolEnabled is not null && !_isKernelToolEnabled(command!))
                throw new InvalidOperationException(
                    McpText.Format(
                        "Команда «{0}» отключена в настройках плагина BimContour MCP: пакет не выполнен.",
                        "The command '{0}' is disabled in the BimContour MCP plugin settings: the batch was not executed.",
                        command));

            // Accept both the HTTP command name and the MCP tool name of a step.
            if (command!.StartsWith("revit_", StringComparison.OrdinalIgnoreCase))
                command = command.Substring("revit_".Length);

            var stepParameters = step["params"] as JObject ?? new JObject();
            batch.Add(new BatchStep(command, Convert(stepParameters)));
        }

        var result = _executor.ExecuteBatch(batch, stopOnError, dryRun, approvalToken);
        return JObject.Parse(result.ToJsonString());
    }

    private static StjJsonObject Convert(JObject value)
        => StjNode.Parse(value.ToString(Formatting.None)) as StjJsonObject ?? new StjJsonObject();
}

/// <summary>
///     Builds the bridge commands of the ported kernel. The ported tool catalogue is the source of
///     names: every tool it declares becomes a command whose bare name exists in the ported registry.
///     The hidden <c>create_spot_elevation</c> command stays unexposed, as upstream.
/// </summary>
public static class PortedMcpCommandFactory
{
    /// <summary>Creates one adapter per ported tool, plus the batch tool.</summary>
    /// <param name="executor">The shared kernel executor.</param>
    /// <param name="registry">The ported command registry.</param>
    /// <param name="isKernelToolEnabled">
    ///     The user's per-tool permission for kernel commands, passed to the batch tool so its steps
    ///     respect it.
    /// </param>
    public static IReadOnlyList<IRevitMcpCommand> Create(
        PortedCommandExecutor executor,
        CommandRegistry registry,
        Func<string, bool>? isKernelToolEnabled = null)
    {
        if (executor is null) throw new ArgumentNullException(nameof(executor));
        if (registry is null) throw new ArgumentNullException(nameof(registry));

        var commands = new List<IRevitMcpCommand>();
        foreach (var definition in PortedToolCatalog.All)
        {
            if (definition.Hidden) continue;

            if (string.Equals(definition.Name, "revit_batch", StringComparison.OrdinalIgnoreCase))
            {
                commands.Add(new PortedBatchCommand(definition.ReadOnly, "high", executor, isKernelToolEnabled));
                continue;
            }

            var commandName = definition.KernelCommand
                              ?? (definition.Name.StartsWith("revit_", StringComparison.OrdinalIgnoreCase)
                                  ? definition.Name.Substring("revit_".Length)
                                  : definition.Name);

            if (!registry.TryGet(commandName, out var command) || command is null)
                throw new InvalidOperationException(
                    $"The ported tool '{definition.Name}' has no command '{commandName}' in the kernel registry.");

            commands.Add(new PortedMcpCommand(
                definition.Name,
                commandName,
                definition.ReadOnly,
                command.RiskLevel,
                executor));
        }

        return commands;
    }
}
