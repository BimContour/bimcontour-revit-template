namespace BimContour.Revit.Ui.ViewModels;

/// <summary>
///     Classifies a tab's status message: a clean success summary is informational; errors,
///     validations and summaries reporting problems show the warning icon.
/// </summary>
public enum StatusMessageType
{
    Info,

    Error
}
