using System;

namespace BimContour.Revit.Operations.Core;

/// <summary>Final disposition of a dispatched operation.</summary>
public enum OperationExecutionStatus
{
    /// <summary>The operation committed (or a read-only operation completed) successfully.</summary>
    Succeeded,

    /// <summary>A model write executed and was rolled back to produce a preview.</summary>
    Previewed,

    /// <summary>The operation stopped at a safe boundary; a started write was rolled back.</summary>
    Cancelled,

    /// <summary>The operation was refused or failed. Inspect <see cref="OperationExecutionResult.Error"/>.</summary>
    Failed
}

/// <summary>Non-generic result shared by MCP serialization and direct callers.</summary>
public class OperationExecutionResult
{
    internal OperationExecutionResult(OperationId operationId)
    {
        OperationId = operationId;
    }

    internal OperationExecutionResult(OperationExecutionResult other)
    {
        OperationId = other.OperationId;
        Metadata = other.Metadata;
        Status = other.Status;
        Executed = other.Executed;
        Committed = other.Committed;
        RolledBack = other.RolledBack;
        IsPreview = other.IsPreview;
        Data = other.Data;
        Error = other.Error;
        Verification = other.Verification;
        ApprovalToken = other.ApprovalToken;
        ApprovalExpiresAt = other.ApprovalExpiresAt;
        DurationMs = other.DurationMs;
        DocumentKey = other.DocumentKey;
        ChangeSet = other.ChangeSet;
        PreflightReport = other.PreflightReport;
        PreviewTicket = other.PreviewTicket;
        PartiallyCommitted = other.PartiallyCommitted;
    }

    public OperationId OperationId { get; }
    public OperationMetadata? Metadata { get; internal set; }
    public OperationExecutionStatus Status { get; internal set; }
    public bool IsSuccess => Status is OperationExecutionStatus.Succeeded or OperationExecutionStatus.Previewed;
    public bool Executed { get; internal set; }
    public bool Committed { get; internal set; }
    public bool RolledBack { get; internal set; }
    public bool IsPreview { get; internal set; }

    /// <summary><c>rollback</c> for a write preview, otherwise <c>none</c>.</summary>
    public string PreviewKind => IsPreview ? "rollback" : "none";

    public object? Data { get; internal set; }
    public OperationError? Error { get; internal set; }
    public OperationVerification? Verification { get; internal set; }
    public string? ApprovalToken { get; internal set; }
    public DateTime? ApprovalExpiresAt { get; internal set; }
    public long DurationMs { get; internal set; }
    public string? DocumentKey { get; internal set; }

    /// <summary>Normalized proposed/actual diff when the operation supports preview descriptions.</summary>
    public OperationChangeSet? ChangeSet { get; internal set; }

    /// <summary>Per-target constraint verdict computed before execution, when supported.</summary>
    public OperationPreflightReport? PreflightReport { get; internal set; }

    /// <summary>Opaque preview proof for a reviewed ribbon commit; never serialized to MCP/client logs.</summary>
    public OperationPreviewTicket? PreviewTicket { get; internal set; }

    /// <summary>Some (not all) requested effects were committed by a partial-commit operation.</summary>
    public bool PartiallyCommitted { get; internal set; }

    /// <summary>Stable preview id, safe for correlation in MCP envelopes and history.</summary>
    public string? PreviewId => PreviewTicket?.PreviewId;
}

/// <summary>Typed result returned by direct callers; <see cref="Result"/> is default when the call failed.</summary>
public sealed class OperationExecutionResult<TResult> : OperationExecutionResult
{
    /// <summary>Wraps a type-erased result for a caller that knows the operation's result type.</summary>
    public OperationExecutionResult(OperationExecutionResult other) : base(other)
    {
        Result = other.Data is TResult typed ? typed : default;
    }

    public TResult? Result { get; }
}
