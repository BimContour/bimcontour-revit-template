using System.Windows;

namespace BimContour.Revit.Ui.Controls;

/// <summary>
///     The shared plugin UI styles and controls dictionary. Modules merge it by type, not by a
///     pack URI, so the reference follows the stamped Debug copy of the UI assembly.
/// </summary>
public partial class UiResources : ResourceDictionary
{
    /// <summary>Creates the resource dictionary.</summary>
    public UiResources()
    {
        InitializeComponent();
    }
}
