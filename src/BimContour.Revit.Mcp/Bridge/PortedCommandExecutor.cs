using System;
using System.Collections.Generic;
using System.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Mcp.Ported;
using BimContour.Revit.Mcp.Ported.Commands;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StjJsonObject = System.Text.Json.Nodes.JsonObject;
using StjNode = System.Text.Json.Nodes.JsonNode;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Runs the command kernel ported from KenLP/RevitMCPServer on the Revit thread. The ported
///     dispatcher owns its own queue, transactions, dry-run rollback, approval tokens, read-back and
///     audit; this executor only bridges its async API to the bridge thread and owns the external
///     event that drains the queue.
/// </summary>
public sealed class PortedCommandExecutor : IPortedCommandInvoker, IDisposable
{
    private readonly RevitMCPExternalEventHandler _handler;
    private readonly ExternalEvent _externalEvent;
    private readonly CommandRegistry _registry;
    private int _inFlight;

    /// <summary>Creates the executor and its external event; must be called on the Revit thread.</summary>
    /// <param name="registry">The ported command registry.</param>
    /// <param name="gates">Write-gate settings; defaults when <see langword="null" />.</param>
    /// <param name="audit">Audit sink; <see langword="null" /> disables auditing.</param>
    /// <param name="dialogs">Dialog policy monitor; <see langword="null" /> leaves Revit dialogs alone.</param>
    public PortedCommandExecutor(
        CommandRegistry registry,
        WriteGateOptions? gates = null,
        IAuditSink? audit = null,
        DialogMonitor? dialogs = null)
    {
        if (registry is null) throw new ArgumentNullException(nameof(registry));

        _registry = registry;
        _handler = new RevitMCPExternalEventHandler(registry);
        _externalEvent = ExternalEvent.Create(new DispatcherEvent(this));
        _handler.AttachExternalEvent(_externalEvent);
        _handler.ConfigureWriteGates(audit, gates);
        _handler.ConfigureDialogs(dialogs);
    }

    /// <summary>Whether a ported request is queued or running.</summary>
    public bool IsBusy => Volatile.Read(ref _inFlight) > 0;

    /// <inheritdoc />
    public Ported.MutationMode MutationMode => _handler.MutationMode;

    /// <inheritdoc />
    public IReadOnlyList<string> PackCommandNames => _registry.Packs.SelectMany(report => report.Commands).ToList();

    /// <summary>Runs one ported command and waits for its result envelope.</summary>
    /// <param name="commandName">The ported command name, without the <c>revit_</c> prefix.</param>
    /// <param name="parameters">The command parameters.</param>
    /// <param name="dryRun">Whether the transaction is rolled back after execution.</param>
    /// <param name="approvalToken">The preview approval token, when the gate requires one.</param>
    public StjJsonObject Execute(string commandName, StjJsonObject parameters, bool dryRun, string? approvalToken)
    {
        Interlocked.Increment(ref _inFlight);
        try
        {
            var task = _handler.EnqueueAsync(
                commandName,
                parameters,
                dryRun,
                new RequestMeta(null, null, null, approvalToken));
            return task.GetAwaiter().GetResult();
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    /// <summary>Runs a batch of ported commands in one Revit transaction and waits for its envelope.</summary>
    /// <param name="steps">The dated commands to run.</param>
    /// <param name="stopOnError">Whether the first failure rolls the whole batch back.</param>
    /// <param name="dryRun">Whether the transaction is rolled back after execution.</param>
    /// <param name="approvalToken">The preview approval token, when the gate requires one.</param>
    public StjJsonObject ExecuteBatch(
        IList<BatchStep> steps,
        bool stopOnError,
        bool dryRun,
        string? approvalToken)
    {
        Interlocked.Increment(ref _inFlight);
        try
        {
            var task = _handler.EnqueueBatchAsync(
                steps,
                stopOnError,
                dryRun,
                new RequestMeta(null, null, null, approvalToken));
            return task.GetAwaiter().GetResult();
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    /// <inheritdoc />
    public bool TryGetReadOnly(string? commandName, out bool readOnly)
    {
        readOnly = false;
        var name = BareName(commandName);
        if (_registry.TryGet(name, out var command) && command is not null)
        {
            readOnly = command.IsReadOnly;
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    public JObject Invoke(string commandName, JObject parameters, bool dryRun, string? approvalToken)
    {
        if (parameters is null) throw new ArgumentNullException(nameof(parameters));

        var name = BareName(commandName);
        var args = StjNode.Parse(parameters.ToString(Formatting.None)) as StjJsonObject
                   ?? new StjJsonObject();
        var result = Execute(name, args, dryRun, approvalToken);
        return JObject.Parse(result.ToJsonString());
    }

    /// <inheritdoc />
    public void AcceptRequests(bool accepting) => _handler.AcceptRequests(accepting);

    public void Dispose()
    {
        AcceptRequests(false);
        _externalEvent.Dispose();
    }

    /// <summary>Accepts the MCP tool name and the bare HTTP command name of the ported kernel.</summary>
    private static string BareName(string? commandName)
    {
        if (string.IsNullOrWhiteSpace(commandName)) return string.Empty;

        if (PortedToolCatalog.TryGet(commandName, out var definition)
            && !string.IsNullOrWhiteSpace(definition?.KernelCommand))
            return definition!.KernelCommand!;

        return commandName!.StartsWith("revit_", StringComparison.OrdinalIgnoreCase)
            ? commandName.Substring("revit_".Length)
            : commandName;
    }

    private sealed class DispatcherEvent : IExternalEventHandler
    {
        private readonly PortedCommandExecutor _owner;

        public DispatcherEvent(PortedCommandExecutor owner)
        {
            _owner = owner;
        }

        public void Execute(UIApplication application)
        {
            using var busy = Ui.Progress.BusyProgress.Begin(application);
            _owner._handler.Execute(application);
        }

        public string GetName() => "BimContour MCP command kernel";
    }
}
