using System;
using System.Collections.Generic;
using System.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations;

/// <summary>
///     Revit-facing typed operation. The implementation receives the live document only from the
///     shared dispatcher; it never opens or commits its own transaction.
/// </summary>
public interface IRevitOperation<TInput, TResult>
{
    /// <summary>Stable identity, description and read-only/write kind.</summary>
    OperationMetadata Metadata { get; }

    /// <summary>Validates typed input before the document or a transaction is touched.</summary>
    OperationValidationResult Validate(TInput input, OperationValidationContext context);

    /// <summary>Executes the work on the Revit thread inside the dispatcher's transaction.</summary>
    TResult Execute(TInput input, RevitOperationContext context);
}

/// <summary>Optional read-back for a Revit operation, run after a successful commit.</summary>
public interface IVerifiableRevitOperation<TInput, TResult>
{
    OperationVerification Verify(TInput input, TResult result, RevitOperationContext context);
}

/// <summary>Optional preview baseline, proposed change description and live freshness check.</summary>
public interface IRevitPreviewOperation<TInput, TResult>
{
    object? CaptureBaseline(TInput input, RevitOperationContext context);
    OperationChangeSet DescribeChanges(TInput input, object? baseline, TResult result, RevitOperationContext context);
    OperationFreshness CheckFreshness(TInput input, object? baseline, RevitOperationContext context);
}

/// <summary>Optional per-element edit-constraint inspection run before any transaction starts.</summary>
public interface IRevitPreflightOperation<TInput>
{
    OperationPreflightReport Inspect(TInput input, RevitOperationContext context);
}

/// <summary>Optional supported exclusions applied by a reviewed preview.</summary>
public interface IRevitExcludableOperation<TInput>
{
    TInput WithExcludedTargets(TInput input, IReadOnlyCollection<string> stableTargetIds);
}

/// <summary>Revit objects and shared call context available to one operation execution.</summary>
public sealed class RevitOperationContext
{
    internal RevitOperationContext(UIApplication? application, Document? document, OperationCallContext call)
    {
        Application = application;
        Document = document;
        Call = call ?? throw new ArgumentNullException(nameof(call));
    }

    /// <summary>The live Revit UI application, or null in a headless document fixture. Valid only on the Revit thread.</summary>
    public UIApplication? Application { get; }

    /// <summary>The active document captured by the dispatcher when the request started.</summary>
    public Document? Document { get; }

    /// <summary>The entry-point-neutral call context (preview flag, cancellation, progress).</summary>
    public OperationCallContext Call { get; }

    public OperationMetadata Metadata => Call.Metadata;
    public bool IsPreview => Call.IsPreview;
    public OperationInvocationSource Source => Call.Source;
    public CancellationToken Cancellation => Call.Cancellation;

    /// <summary>Returns the active document or reports the stable <c>no_document</c> error.</summary>
    public Document RequireDocument()
        => Document ?? throw new OperationException(OperationErrorCodes.NoDocument,
            "The operation requires an active document. Open a model and retry.");

    /// <summary>Returns the live UI application or reports that this host has no UI context.</summary>
    public UIApplication RequireApplication()
        => Application ?? throw new OperationException(OperationErrorCodes.ExecutionFailed,
            "This operation requires a live Revit UI application.");

    /// <summary>Reports operation-defined progress to the ribbon presenter or logs.</summary>
    public void Report(string message, int processed = 0, int total = 0) => Call.Report(message, processed, total);

    public void ThrowIfCancellationRequested() => Call.ThrowIfCancellationRequested();
}
