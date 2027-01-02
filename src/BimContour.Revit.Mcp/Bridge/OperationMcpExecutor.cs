using System;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Mcp.Ported;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StjJsonNode = System.Text.Json.Nodes.JsonNode;
using StjJsonSerializer = System.Text.Json.JsonSerializer;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Runs MCP operation tools on the Revit thread through one shared external event. The
///     operation dispatcher owns validation, the active-document check, transactions, rollback
///     previews, single-use approvals, read-back and audit; this adapter only marshals the request
///     and converts the result to the existing MCP JSON envelope.
/// </summary>
public sealed class OperationMcpExecutor : IDisposable
{
    private readonly OperationRegistry _operations;
    private readonly OperationApprovalStore _approvals = new();
    private readonly AuditLog? _audit;
    private readonly Func<bool> _allowModifyingCommands;
    private readonly OperationEventHandler _handler = new();
    private readonly ExternalEvent _externalEvent;
    private readonly CommandExecutionState _execution = new();
    private readonly object _gate = new();

    public OperationMcpExecutor(
        OperationRegistry operations,
        AuditLog? audit,
        Func<bool> allowModifyingCommands)
    {
        _operations = operations ?? throw new ArgumentNullException(nameof(operations));
        _audit = audit;
        _allowModifyingCommands = allowModifyingCommands ?? throw new ArgumentNullException(nameof(allowModifyingCommands));
        _externalEvent = ExternalEvent.Create(new OperationGuard(this));
    }

    public bool IsBusy => _execution.IsBusy;

    public bool IsReadOnly(string toolName)
        => _operations.TryGetMcpTool(toolName, out var registration)
           && registration?.Metadata.Kind == OperationKind.ReadOnly;

    /// <summary>Executes one tool call and waits synchronously for its JSON envelope.</summary>
    public JObject Invoke(string toolName, JObject parameters, string requestId)
    {
        lock (_gate)
        {
            var stopwatch = Stopwatch.StartNew();
            if (!_execution.TryBegin(out var request))
                throw new InvalidOperationException(
                    McpText.Format(
                        "Предыдущая операция ещё выполняется в Revit: повторите запрос позже.",
                        "The previous operation is still running in Revit: retry later."));

            _handler.Prepare(toolName, parameters, requestId);
            try
            {
                var raised = _externalEvent.Raise();
                if (raised is ExternalEventRequest.Denied or ExternalEventRequest.TimedOut)
                    throw new InvalidOperationException(
                        McpText.Format(
                            "Revit занят: операция «{0}» не поставлена в очередь выполнения.",
                            "Revit is busy: the operation '{0}' was not queued.",
                            toolName));
            }
            catch
            {
                _execution.Complete(request);
                throw;
            }

            if (_handler.WaitForCompletion(BridgeTiming.CommandWaitMilliseconds))
            {
                _execution.Complete(request);
                return _handler.TakeResult();
            }

            switch (_execution.OnTimeout(request))
            {
                case CommandTimeoutOutcome.Completed:
                    return _handler.TakeResult();

                case CommandTimeoutOutcome.Started:
                    if (_handler.WaitForCompletion(BridgeTiming.CompletionGraceMilliseconds))
                    {
                        _execution.Complete(request);
                        return _handler.TakeResult();
                    }
                    RecordUnknown(toolName, parameters, requestId, stopwatch.ElapsedMilliseconds);
                    throw new TimeoutException("The operation started and its outcome is unknown. Inspect the model before retrying.");

                default:
                    throw new TimeoutException(
                        McpText.Format(
                            "Операция «{0}» не ответила за {1} мин.",
                            "The operation '{0}' did not answer within {1} min.",
                            toolName,
                            BridgeTiming.CommandWaitMilliseconds / 60000));
            }
        }
    }

    public void Dispose() => _externalEvent.Dispose();

    private void RecordUnknown(string toolName, JObject parameters, string requestId, long durationMs)
    {
        try
        {
            _operations.TryGetMcpTool(toolName, out var registration);
            string? documentHash = null;
            if (!string.IsNullOrEmpty(_handler.TargetKey)) documentHash = OperationJson.Sha256(_handler.TargetKey!);
            string? inputHash = null;
            try
            {
                using var document = JsonDocument.Parse(parameters.ToString(Formatting.None));
                inputHash = OperationJson.Sha256(OperationJson.Canonicalize(document.RootElement));
            }
            catch
            {
            }
            OperationHub.History.TryAppend(OperationHistoryEntry.UnknownOutcome(
                registration?.Metadata.Id ?? default,
                OperationInvocationSource.Mcp,
                DateTime.UtcNow,
                requestId,
                durationMs,
                documentHash,
                inputHash));
        }
        catch
        {
            // Unknown-outcome bookkeeping is best-effort and never masks the timeout.
        }
    }

    private JObject ExecuteOnRevitThread(UIApplication application)
    {
        var targetKey = _handler.TargetKey;
        var audit = _audit is null
            ? null
            : new Action<OperationAuditRecord>(record => WriteAudit(_audit, record));
        var runtime = new RevitOperationRuntime(application, audit);
        var dispatcher = new OperationDispatcher(_operations, runtime, _approvals);

        using var document = JsonDocument.Parse(_handler.ArgumentsJson);
        var result = OperationMcpCatalog.Invoke(
            dispatcher,
            _operations,
            _handler.ToolName,
            document.RootElement,
            _allowModifyingCommands(),
            _handler.RequestId,
            expectedDocumentKey: targetKey);
        _operations.TryGet(result.OperationId, out var registration);
        return ToEnvelope(result, registration);
    }

    private static void WriteAudit(AuditLog audit, OperationAuditRecord record)
    {
        if (record.IsReadOnly && !audit.IncludeReads) return;
        audit.Write(new AuditRecord
        {
            TimestampUtc = record.TimestampUtc,
            Id = record.RequestId ?? Guid.NewGuid().ToString("N").Substring(0, 12),
            Command = record.ToolName ?? record.OperationId,
            Kind = record.Kind.ToString(),
            DryRun = record.IsPreview,
            Ok = record.Ok,
            ErrorCode = record.ErrorCode,
            DurationMs = record.DurationMs,
            DocumentKey = record.DocumentKey,
            Parameters = record.Input?.DeepClone(),
            Verify = record.Verification?.DeepClone(),
            Approval = record.Approval?.DeepClone(),
            Client = record.Client,
            Trace = record.Trace
        });
    }

    internal static JObject ToEnvelope(OperationExecutionResult result, OperationRegistration? registration)
    {
        var envelope = new JObject
        {
            ["ok"] = result.IsSuccess,
            ["previewKind"] = result.PreviewKind,
            ["executed"] = result.Executed,
            ["committed"] = result.Committed,
            ["rolledBack"] = result.RolledBack
        };
        if (result.IsPreview) envelope["dryRun"] = true;
        if (result.PreviewId is not null) envelope["previewId"] = result.PreviewId;

        JToken? data = null;
        if (result.Data is not null && registration is not null)
        {
            var node = registration.SerializeResult(result.Data);
            if (node is not null) data = JToken.Parse(node.ToJsonString());
        }

        // Committed data is returned even when read-back made the envelope an error, so the
        // caller still sees exactly what was written.
        if (data is not null) envelope["data"] = data;
        if (result.ChangeSet is not null)
        {
            var changeSet = ToJToken(result.ChangeSet);
            if (changeSet is not null) (data as JObject ?? envelope)["changeSet"] = changeSet;
        }
        if (result.PreflightReport is not null)
        {
            var preflight = JObject.Parse(result.PreflightReport.ToJson().ToJsonString());
            preflight["fingerprint"] = result.PreflightReport.Fingerprint;
            (data as JObject ?? envelope)["preflight"] = preflight;
        }
        if (result.Verification is not null)
        {
            var verify = JToken.Parse(result.Verification.ToJson().ToJsonString());
            if (data is JObject dataObject) dataObject["verify"] = verify;
            else envelope["verify"] = verify;
        }

        if (result.Status == OperationExecutionStatus.Previewed && result.ApprovalToken is not null)
        {
            var target = data as JObject ?? envelope;
            target["approvalToken"] = result.ApprovalToken;
            target["approvalExpiresAt"] = result.ApprovalExpiresAt?.ToUniversalTime()
                .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }

        if (!result.IsSuccess && result.Error is not null)
        {
            var error = new JObject
            {
                ["code"] = result.Error.Code,
                ["message"] = result.Error.Message
            };
            if (result.Error.ExceptionType is not null) error["type"] = result.Error.ExceptionType;
            if (result.Error.Details is not null) error["details"] = ToJToken(result.Error.Details);
            envelope["error"] = error;
        }

        return envelope;
    }

    private static JToken? ToJToken(object? value)
    {
        if (value is null) return null;
        StjJsonNode? node;
        try
        {
            node = StjJsonSerializer.SerializeToNode(value, value.GetType(), OperationJson.Options);
        }
        catch
        {
            node = StjJsonNode.Parse(StjJsonSerializer.Serialize(value));
        }
        return node is null ? null : JToken.Parse(node.ToJsonString());
    }

    private sealed class OperationGuard : IExternalEventHandler
    {
        private readonly OperationMcpExecutor _owner;
        public OperationGuard(OperationMcpExecutor owner) => _owner = owner;

        public void Execute(UIApplication application)
        {
            if (!_owner._execution.TryStartExecution()) return;
            try
            {
                using var busy = Ui.Progress.BusyProgress.Begin(application);
                _owner._handler.Execute(application, _owner);
            }
            finally
            {
                _owner._execution.FinishExecution();
            }
        }

        public string GetName() => nameof(OperationMcpExecutor);
    }

    private sealed class OperationEventHandler : IExternalEventHandler, IWaitableExternalEventHandler
    {
        private readonly ManualResetEventSlim _completed = new(false);
        private Document? _target;
        private string _toolName = string.Empty;
        private JObject _arguments = new();
        private string _requestId = string.Empty;
        private JObject? _result;
        private Exception? _error;

        public string ToolName => _toolName;
        public string ArgumentsJson => _arguments.ToString(Formatting.None);
        public string RequestId => _requestId;
        public string? TargetKey { get; private set; }

        public void Prepare(string toolName, JObject arguments, string requestId)
        {
            _target = DocumentTarget.Current;
            // An empty (non-null) key records that the request was prepared without an active
            // document: if one appears before Revit runs the event, the dispatcher rejects it
            // as a wrong document instead of applying a write the client never inspected.
            TargetKey = _target is null
                ? string.Empty
                : RevitOperationRuntime.DocumentKey(_target) ?? string.Empty;
            _toolName = toolName;
            _arguments = (JObject)arguments.DeepClone();
            _requestId = requestId;
            _result = null;
            _error = null;
            _completed.Reset();
        }

        public void Execute(UIApplication application, OperationMcpExecutor owner)
        {
            try
            {
                _result = owner.ExecuteOnRevitThread(application);
            }
            catch (Exception exception)
            {
                _error = exception;
            }
            finally
            {
                _completed.Set();
            }
        }

        public void Execute(UIApplication application) => throw new NotSupportedException();

        public JObject TakeResult()
        {
            if (_error is not null)
                throw new InvalidOperationException(_error.Message, _error);
            return _result ?? new JObject { ["ok"] = false, ["error"] = new JObject { ["code"] = "internal", ["message"] = "No result." } };
        }

        public bool WaitForCompletion(int timeoutMilliseconds = 10000) => _completed.Wait(timeoutMilliseconds);
        public string GetName() => nameof(OperationMcpExecutor);
    }
}
