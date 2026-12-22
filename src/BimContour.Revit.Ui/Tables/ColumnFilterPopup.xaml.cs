using System.Windows.Controls;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     The content of a column header's filter popup; its view model is set by the table filter
///     controller directly (the template's <c>DataContext="{x:Null}"</c> keeps the content silent
///     until the first open).
/// </summary>
public sealed partial class ColumnFilterPopup : UserControl
{
    public ColumnFilterPopup()
    {
        InitializeComponent();
    }
}
