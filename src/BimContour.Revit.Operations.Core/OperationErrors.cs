using System;
using System.Collections.Generic;

namespace BimContour.Revit.Operations.Core;

/// <summary>Stable error codes returned by the shared dispatcher and the MCP adapter.</summary>
public static class OperationErrorCodes
{
    public const string InvalidArguments = "invalid_arguments";
    public const string NotRegistered = "operation_not_registered";
    public const string NotAvailable = "operation_not_available";
    public const string NoDocument = "no_document";
    public const string WrongDocument = "wrong_document";
    public const string ReadOnlyDocument = "read_only_document";
    public const string PermissionDenied = "permission_denied";
    public const string Cancelled = "cancelled";
    public const string ExecutionFailed = "execution_failed";
    public const string CommitFailed = "commit_failed";
    public const string VerifyFailed = "verify_failed";
    public const string StalePreview = "stale_preview";
    public const string PreflightBlocked = "preflight_blocked";
    public const string PreflightReviewRequired = "preflight_review_required";
    public const string PreflightFailed = "preflight_failed";
    public const string PreviewFailed = "preview_failed";
    public const string ApprovalRequired = "approval_required";
    public const string ApprovalMismatch = "approval_mismatch";
    public const string ApprovalUnsupported = "approval_unsupported";
}

/// <summary>An expected, reportable failure raised by an operation implementation.</summary>
public sealed class OperationException : Exception
{
    /// <summary>Creates a reportable failure with a stable code.</summary>
    /// <param name="code">One of <see cref="OperationErrorCodes"/> or a module-specific code.</param>
    /// <param name="message">Human-readable message.</param>
    /// <param name="details">Optional structured detail, serialized for MCP when present.</param>
    /// <param name="innerException">Optional cause.</param>
    public OperationException(string code, string message, object? details = null, Exception? innerException = null)
        : base(message, innerException)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("An error code is required.", nameof(code));
        Code = code;
        Details = details;
    }

    /// <summary>The stable error code.</summary>
    public string Code { get; }

    /// <summary>Optional structured detail.</summary>
    public object? Details { get; }
}

/// <summary>Error payload of a failed operation.</summary>
public sealed class OperationError
{
    /// <summary>Creates an error payload.</summary>
    public OperationError(string code, string message, string? exceptionType = null, object? details = null)
    {
        Code = string.IsNullOrWhiteSpace(code) ? OperationErrorCodes.ExecutionFailed : code;
        Message = message ?? string.Empty;
        ExceptionType = exceptionType;
        Details = details;
    }

    /// <summary>Stable error code.</summary>
    public string Code { get; }

    /// <summary>Human-readable message.</summary>
    public string Message { get; }

    /// <summary>CLR exception type for an unexpected failure; null for an expected refusal.</summary>
    public string? ExceptionType { get; }

    /// <summary>Optional structured detail (for example validation issues).</summary>
    public object? Details { get; }
}
