using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace BimContour.Revit.Ui.Controls;

/// <summary>
///     The small circled «i» marker that keeps explanations out of the window text: the
///     <see cref="Hint" /> opens in a tooltip on hover next to the step or field it explains, while the
///     plugin's instruction holds the long version. Place it after a step title or a field label;
///     several markers in one row are fine.
/// </summary>
public partial class InfoHint : UserControl
{
    /// <summary>The explanation shown in the tooltip on hover. Keep it a short paragraph.</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(string), typeof(InfoHint), new PropertyMetadata(string.Empty, OnHintChanged));

    public InfoHint()
    {
        InitializeComponent();
        ApplyHint(string.Empty);
    }

    /// <summary>The explanation shown in the tooltip on hover.</summary>
    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    private static void OnHintChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InfoHint hint) hint.ApplyHint(e.NewValue as string);
    }

    /// <summary>
    ///     Builds the tooltip in code: a <c>TextBlock</c> content gives the paragraph wrapping, and the
    ///     text is copied instead of bound — a binding inside the tooltip's popup does not see the
    ///     control's namescope. The width is generous on purpose: a two-sentence hint should show in
    ///     one or two lines, not break after every few words.
    /// </summary>
    private void ApplyHint(string? text)
    {
        string? hint = string.IsNullOrWhiteSpace(text) ? null : text;
        ToolTip = hint is null
            ? null
            : new ToolTip
            {
                Content = new TextBlock
                {
                    Text = hint,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 620
                }
            };
        AutomationProperties.SetHelpText(this, hint ?? string.Empty);
    }
}
