namespace BimContour.Revit.Ui.Progress;

/// <summary>
///     A progress update: the current step message and the processed/total counters. A
///     <see cref="Total" /> of 0 means the total is unknown, the progress window shows an
///     indeterminate bar.
/// </summary>
public sealed class ProgressReport
{
    public ProgressReport(string message, int processed, int total)
    {
        Message = message ?? string.Empty;
        Processed = processed;
        Total = total;
    }

    public string Message { get; }

    public int Processed { get; }

    public int Total { get; }
}
