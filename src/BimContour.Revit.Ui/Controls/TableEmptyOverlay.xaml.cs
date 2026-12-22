using System.Windows;
using System.Windows.Controls;

namespace BimContour.Revit.Ui.Controls;

/// <summary>
///     The empty state of a table: a centred hint over the grid, shown only while the table has no
///     visible rows. The text belongs to the hosting view model.
/// </summary>
public partial class TableEmptyOverlay : UserControl
{
    /// <summary>Whether the hint is shown; true when the table has no visible rows.</summary>
    public static readonly DependencyProperty IsEmptyProperty = DependencyProperty.Register(
        nameof(IsEmpty), typeof(bool), typeof(TableEmptyOverlay), new PropertyMetadata(false));

    /// <summary>The hint text: no run yet, an empty run or filters that matched nothing.</summary>
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(TableEmptyOverlay), new PropertyMetadata(string.Empty));

    public TableEmptyOverlay()
    {
        InitializeComponent();
    }

    public bool IsEmpty
    {
        get => (bool)GetValue(IsEmptyProperty);
        set => SetValue(IsEmptyProperty, value);
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
