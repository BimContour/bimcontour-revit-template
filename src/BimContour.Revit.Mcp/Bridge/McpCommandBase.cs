using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     A Revit external event whose result is awaited by the bridge thread: the handler runs on the
///     Revit thread, the caller blocks until the handler signals completion or the timeout expires.
/// </summary>
public interface IWaitableExternalEventHandler : IExternalEventHandler
{
    /// <summary>Blocks until the handler has finished, returning whether it finished in time.</summary>
    bool WaitForCompletion(int timeoutMilliseconds = 10000);
}

/// <summary>
///     Base for the ported commands: creates the Revit external event once and raises it on every
///     execution, waiting synchronously for the Revit thread to produce the result.
/// </summary>
/// <remarks>
///     <para>
///         The event must be created on the Revit thread — the command registry is built from the
///         plugin's <c>OnUiApplicationAvailable</c>, which the host calls synchronously on the first
///         Idling.
///     </para>
///     <para>
///         Every raise goes through <see cref="CommandExecutionState" />: a command accepts one
///         request at a time, and a request whose wait expired before Revit started it is skipped by
///         the guard instead of executing later with the next request's parameters. Without that the
///         agent could receive a timeout and still find the model changed, or two calls could collapse
///         into one execution.
///     </para>
/// </remarks>
public abstract class McpCommandBase : IRevitMcpCommand
{
    private TaskCompletionSource<bool>? _completion;
    private Document? _target;
    private readonly ExternalEvent _externalEvent;
    private readonly CommandExecutionState _execution = new();

    /// <summary>Creates the command with its Revit-side handler.</summary>
    /// <param name="handler">The handler that runs the Revit API work.</param>
    /// <param name="uiApplication">The live UI application; kept for the constructor signature of the ported commands.</param>
    protected McpCommandBase(IWaitableExternalEventHandler handler, UIApplication uiApplication)
    {
        Handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _ = uiApplication ?? throw new ArgumentNullException(nameof(uiApplication));
        _externalEvent = ExternalEvent.Create(new ExecutionGuard(this));
    }

    /// <summary>The Revit-side handler of this command.</summary>
    protected IWaitableExternalEventHandler Handler { get; }

    /// <summary>Whether a request of this command is still queued in Revit or running there.</summary>
    public bool IsBusy => _execution.IsBusy;

    /// <inheritdoc />
    public abstract string CommandName { get; }

    /// <inheritdoc />
    public virtual bool IsReadOnly => false;

    /// <inheritdoc />
    public abstract object Execute(Newtonsoft.Json.Linq.JObject parameters, string requestId);

    /// <summary>
    ///     Raises the external event and waits for the handler to finish. Returns false only when the
    ///     Revit work did not produce a result in time; the caller reports a timeout to the agent.
    /// </summary>
    /// <param name="timeoutMilliseconds">How long to wait for the Revit thread.</param>
    /// <exception cref="McpCommandBusyException">The previous request of this command is still pending.</exception>
    protected bool RaiseAndWaitForCompletion(int timeoutMilliseconds = BridgeTiming.CommandWaitMilliseconds)
    {
        if (!_execution.TryBegin(out var request))
            throw new McpCommandBusyException(CommandName);

        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _completion = completion;
        _target = DocumentTarget.Current;
        ExternalEventRequest raised;
        try
        {
            raised = _externalEvent.Raise();
        }
        catch
        {
            _execution.Complete(request);
            throw;
        }

        if (raised is ExternalEventRequest.Denied or ExternalEventRequest.TimedOut)
        {
            // Revit refused the event (busy or shutting down): nothing will ever run, so the slot
            // must be released and the agent told to retry.
            _execution.Complete(request);
            throw new McpCommandBusyException(
                CommandName,
                McpText.Format(
                    "Revit занят и не принял команду «{0}»: повторите запрос позже.",
                    "Revit is busy and did not accept the command '{0}': retry the request later.",
                    CommandName));
        }

        if (completion.Task.Wait(timeoutMilliseconds))
        {
            _execution.Complete(request);
            return true;
        }

        switch (_execution.OnTimeout(request))
        {
            case CommandTimeoutOutcome.Completed:
                // The handler finished between the failed wait and the timeout bookkeeping: the
                // result is there, report it instead of a timeout.
                return completion.Task.GetAwaiter().GetResult();

            case CommandTimeoutOutcome.Started:
                // Revit already began the work and cannot be interrupted; give it a short grace so
                // the agent learns what actually happened instead of getting a timeout for a change
                // that was applied.
                if (completion.Task.Wait(BridgeTiming.CompletionGraceMilliseconds))
                {
                    _execution.Complete(request);
                    return true;
                }

                throw new TimeoutException("Execution started. Its outcome is unknown. Inspect the model before retrying.");

            default:
                // The queued event was cancelled; the guard skips the Revit work when Revit gets to
                // it, so the model stays untouched.
                return false;
        }
    }

    private sealed class ExecutionGuard : IExternalEventHandler
    {
        private readonly McpCommandBase _owner;

        public ExecutionGuard(McpCommandBase owner)
        {
            _owner = owner;
        }

        public void Execute(UIApplication app)
        {
            // A cancelled request must not run: the bridge already told the agent it timed out.
            if (!_owner._execution.TryStartExecution()) return;

            // One agent action is one undo step: the ported commands open their own transactions, and
            // the group merges them so Ctrl+Z reverts the whole call, not a part of it.
            var completion = _owner._completion!;
            Exception? failure = null;
            try
            {
                using var busy = Ui.Progress.BusyProgress.Begin(app);
                if (!_owner.IsReadOnly) DocumentTarget.Verify(_owner._target, app);
                using var group = _owner.IsReadOnly ? null : TryStartGroup(app);
                _owner.Handler.Execute(app);
                if (group is not null && group.Assimilate() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Transaction group did not commit.");
            }
            catch (Exception exception) { failure = exception; }
            finally
            {
                _owner._execution.FinishExecution();
                if (failure is null) completion.SetResult(true);
                else completion.SetException(failure);
            }
        }

        private TransactionGroup? TryStartGroup(UIApplication app)
        {
            try
            {
                var document = app.ActiveUIDocument?.Document;
                if (document is null || document.IsReadOnly) return null;

                var group = new TransactionGroup(document, "MCP: " + _owner.CommandName);
                try
                {
                    group.Start();
                    return group;
                }
                catch (Exception)
                {
                    group.Dispose();
                    return null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public string GetName() => _owner.Handler.GetName();
    }
}
