using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BimContour.Revit.Ui.Controls;

/// <summary>
///     The notification bar under a tab's content: a tinted card with an accent rail, a read-only
///     selectable message and a warning icon shown only when the message reports an error.
/// </summary>
public partial class StatusMessageBar : UserControl
{
    /// <summary>The message text; empty when there is nothing to report.</summary>
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(StatusMessageBar), new PropertyMetadata(string.Empty));

    /// <summary>Whether the message reports an error, so the warning icon is shown.</summary>
    public static readonly DependencyProperty IsErrorProperty = DependencyProperty.Register(
        nameof(IsError), typeof(bool), typeof(StatusMessageBar), new PropertyMetadata(false));

    /// <summary>Whether a long operation is in progress, so the spinner is shown.</summary>
    public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(
        nameof(IsBusy), typeof(bool), typeof(StatusMessageBar), new PropertyMetadata(false));

    /// <summary>The warning icon; the plugin supplies it from its own resources.</summary>
    public static readonly DependencyProperty IconSourceProperty = DependencyProperty.Register(
        nameof(IconSource), typeof(ImageSource), typeof(StatusMessageBar), new PropertyMetadata(null));

    public StatusMessageBar()
    {
        InitializeComponent();
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    public ImageSource? IconSource
    {
        get => (ImageSource?)GetValue(IconSourceProperty);
        set => SetValue(IconSourceProperty, value);
    }
}
