using System;
using System.Text.Json.Nodes;
using System.Threading;

namespace BimContour.Revit.Operations.Core;

/// <summary>Snapshot of the active document taken on the Revit thread before dispatch.</summary>
public sealed class OperationDocumentInfo
{
    public OperationDocumentInfo(string? key, bool isReadOnly)
    {
        Key = string.IsNullOrEmpty(key) ? null : key;
        IsReadOnly = isReadOnly;
    }

    public string? Key { get; }
    public bool IsReadOnly { get; }
    public bool IsPresent => Key is not null;
}

/// <summary>
///     Host adapter port. The core dispatcher owns policy and ordering; the Revit adapter only
///     reports the live document, opens a real transaction and forwards the audit record.
/// </summary>
public interface IOperationRuntime
{
    /// <summary>Returns the active document snapshot. Must run on the Revit thread.</summary>
    OperationDocumentInfo GetActiveDocument();

    /// <summary>Opens the single transaction owned by the dispatcher for one model write.</summary>
    IOperationTransaction BeginTransaction(OperationMetadata metadata, bool preview);

    /// <summary>Creates the entry-point-specific value exposed as <see cref="OperationCallContext.NativeContext"/>.</summary>
    object? CreateNativeContext(OperationCallContext context);

    /// <summary>Receives one final audit record. Implementations must not affect the operation result.</summary>
    void WriteAudit(OperationAuditRecord record);
}

/// <summary>
///     Optional runtime capability for the redacted local operation history. A runtime that does
///     not implement it still executes operations normally.
/// </summary>
public interface IOperationHistoryRuntime
{
    /// <summary>Appends one redacted history record. Must never change the operation result.</summary>
    void WriteHistory(OperationHistoryEntry entry);
}

/// <summary>The dispatcher's transaction port. Revit's Transaction is wrapped by the platform.</summary>
public interface IOperationTransaction : IDisposable
{
    bool IsActive { get; }
    string? FailureDetail { get; }

    /// <summary>Commits the transaction and returns whether Revit accepted the commit.</summary>
    bool Commit();

    /// <summary>Rolls back an active transaction. Idempotent for an already ended transaction.</summary>
    void Rollback();
}

/// <summary>Context handed to an operation body and its read-back.</summary>
public sealed class OperationCallContext
{
    private readonly Action<OperationProgress>? _progress;
    private readonly CancellationToken _cancellation;

    internal OperationCallContext(
        OperationMetadata metadata,
        OperationInvocationSource source,
        bool preview,
        string? documentKey,
        CancellationToken cancellation,
        Action<OperationProgress>? progress)
    {
        Metadata = metadata;
        Source = source;
        IsPreview = preview;
        DocumentKey = documentKey;
        _cancellation = cancellation;
        _progress = progress;
    }

    public OperationMetadata Metadata { get; }
    public OperationInvocationSource Source { get; }

    /// <summary>True when a model write runs in rollback-preview mode.</summary>
    public bool IsPreview { get; }

    public string? DocumentKey { get; }
    public CancellationToken Cancellation => _cancellation;

    /// <summary>Adapter-provided context (the platform puts a RevitOperationContext here).</summary>
    public object? NativeContext { get; internal set; }

    /// <summary>Preflight report computed by the dispatcher before the transaction, when supported.</summary>
    public OperationPreflightReport? PreflightReport { get; internal set; }

    /// <summary>Reports operation-defined progress. A failing presenter never fails the operation.</summary>
    public void Report(string message, int processed = 0, int total = 0)
    {
        try
        {
            _progress?.Invoke(new OperationProgress(OperationProgressStage.Executing, message, processed, total));
        }
        catch
        {
            // Presentation is best-effort.
        }
    }

    /// <summary>Throws <see cref="OperationCanceledException"/> when the caller requested cancellation.</summary>
    public void ThrowIfCancellationRequested() => _cancellation.ThrowIfCancellationRequested();
}

/// <summary>Typed invocation request. The same object shape serves ribbon, tests and MCP.</summary>
public sealed class OperationRequest
{
    public OperationRequest(OperationId operationId, object? input = null)
    {
        OperationId = operationId;
        Input = input;
    }

    public OperationId OperationId { get; }
    public object? Input { get; set; }
    public OperationInvocationSource Source { get; set; } = OperationInvocationSource.Test;

    /// <summary>Requests a rollback preview for a model write. Read-only operations ignore it.</summary>
    public bool Preview { get; set; }

    /// <summary>Permission to start a model write. MCP sets it only when the user allowed modifying commands.</summary>
    public bool AllowWrite { get; set; } = true;

    /// <summary>Optional document key that must still be active when the request executes.</summary>
    public string? ExpectedDocumentKey { get; set; }
    public string? ApprovalToken { get; set; }

    /// <summary>Preview proof for a reviewed non-MCP commit; MCP gets this ticket from the approval store.</summary>
    public OperationPreviewTicket? PreviewTicket { get; set; }
    public CancellationToken Cancellation { get; set; }
    public IProgress<OperationProgress>? Progress { get; set; }
    public string? RequestId { get; set; }
    public string? Client { get; set; }
    public string? Trace { get; set; }
}

/// <summary>One audit line emitted after dispatch, including refusals and previews.</summary>
public sealed class OperationAuditRecord
{
    public DateTime TimestampUtc { get; set; }
    public string? RequestId { get; set; }
    public string OperationId { get; set; } = string.Empty;
    public string? ToolName { get; set; }
    public OperationKind Kind { get; set; }
    public OperationInvocationSource Source { get; set; }
    public bool IsReadOnly => Kind == OperationKind.ReadOnly;
    public bool IsPreview { get; set; }
    public bool Ok { get; set; }
    public string? ErrorCode { get; set; }
    public long DurationMs { get; set; }
    public string? DocumentKey { get; set; }
    public JsonNode? Input { get; set; }
    public JsonNode? Verification { get; set; }
    public JsonNode? Approval { get; set; }
    public string? Client { get; set; }
    public string? Trace { get; set; }
}
