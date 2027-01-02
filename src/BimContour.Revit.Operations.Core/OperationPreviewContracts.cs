using System.Collections.Generic;

namespace BimContour.Revit.Operations.Core;

/// <summary>
///     Optional capability of an operation: capture the live baseline before execution, describe
///     the proposed changes while a preview transaction still sees them, and prove before commit
///     that the targets and relevant values have not changed since the preview.
/// </summary>
public interface IOperationPreview<TInput, TResult>
{
    /// <summary>Captures stable identities and relevant before-values inside the preview transaction.</summary>
    object? CaptureBaseline(TInput input, OperationCallContext context);

    /// <summary>Builds the normalized change set after the body ran and before rollback/commit.</summary>
    OperationChangeSet DescribeChanges(TInput input, object? baseline, TResult result, OperationCallContext context);

    /// <summary>Re-reads the live model and reports every stale target. Must not mutate anything.</summary>
    OperationFreshness CheckFreshness(TInput input, object? baseline, OperationCallContext context);
}

/// <summary>Optional capability: inspect edit constraints before any transaction starts.</summary>
public interface IPreflightOperation<TInput>
{
    OperationPreflightReport Inspect(TInput input, OperationCallContext context);
}

/// <summary>Optional capability: apply supported review exclusions to a typed input.</summary>
public interface IExcludableOperation<TInput>
{
    TInput WithExcludedTargets(TInput input, IReadOnlyCollection<string> stableTargetIds);
}

/// <summary>Implemented by wrappers that expose optional capabilities conditionally.</summary>
public interface IOperationCapabilities
{
    bool SupportsPreview { get; }
    bool SupportsPreflight { get; }
    bool SupportsExclusions { get; }
}
