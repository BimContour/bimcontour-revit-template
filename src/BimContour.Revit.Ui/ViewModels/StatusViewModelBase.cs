using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Ui.ViewModels;

/// <summary>
///     Base for a tab view model that reports its outcome in a status line: the message text and
///     its kind. The view shows the warning icon only for <see cref="StatusMessageType.Error" />.
/// </summary>
public abstract partial class StatusViewModelBase : ObservableObject
{
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private StatusMessageType _statusMessageType = StatusMessageType.Info;

    /// <summary>Whether the status reports an error, so the view shows the warning icon.</summary>
    public bool IsStatusError => StatusMessageType == StatusMessageType.Error;

    /// <summary>
    ///     Sets the status message together with its kind, so the view can show the warning icon
    ///     only for errors. Call on the UI thread.
    /// </summary>
    protected void SetStatus(string message, StatusMessageType type)
    {
        StatusMessage = message;
        StatusMessageType = type;
    }

    partial void OnStatusMessageTypeChanged(StatusMessageType value) => OnPropertyChanged(nameof(IsStatusError));
}
