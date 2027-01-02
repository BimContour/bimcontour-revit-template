using System;

namespace BimContour.Revit.Operations.Core;

/// <summary>Phases reported by the dispatcher and operations to a progress presenter.</summary>
public enum OperationProgressStage
{
    Starting,
    Validating,
    Executing,
    Verifying,
    Committing,
    RollingBack,
    Completed,
    Cancelled,
    Failed
}

/// <summary>A progress snapshot. A total of zero means that the total is not known yet.</summary>
public sealed class OperationProgress
{
    /// <summary>Creates a progress snapshot.</summary>
    public OperationProgress(OperationProgressStage stage, string message = "", int processed = 0, int total = 0)
    {
        Stage = stage;
        Message = message ?? string.Empty;
        Processed = processed;
        Total = total;
    }

    public OperationProgressStage Stage { get; }
    public string Message { get; }
    public int Processed { get; }
    public int Total { get; }
}
