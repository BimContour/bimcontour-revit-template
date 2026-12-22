using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace BimContour.Revit.Ui.Controls;

/// <summary>
///     The action row of a results table: the «Выделить в Revit» button and the outcome message
///     shown as a read-only selectable text box, so an error can be copied. Visibility stays with
///     the hosting view, which owns the condition of the row.
/// </summary>
public partial class SelectionActionBar : UserControl
{
    /// <summary>The command that selects the table's chosen rows in Revit.</summary>
    public static readonly DependencyProperty SelectCommandProperty = DependencyProperty.Register(
        nameof(SelectCommand), typeof(ICommand), typeof(SelectionActionBar), new PropertyMetadata(null));

    /// <summary>Whether the selection button is shown; at least one row must be selected.</summary>
    public static readonly DependencyProperty HasSelectionProperty = DependencyProperty.Register(
        nameof(HasSelection), typeof(bool), typeof(SelectionActionBar), new PropertyMetadata(false));

    /// <summary>The outcome of the last action; empty when there is nothing to report.</summary>
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(SelectionActionBar), new PropertyMetadata(string.Empty));

    public SelectionActionBar()
    {
        InitializeComponent();
    }

    public ICommand? SelectCommand
    {
        get => (ICommand?)GetValue(SelectCommandProperty);
        set => SetValue(SelectCommandProperty, value);
    }

    public bool HasSelection
    {
        get => (bool)GetValue(HasSelectionProperty);
        set => SetValue(HasSelectionProperty, value);
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
