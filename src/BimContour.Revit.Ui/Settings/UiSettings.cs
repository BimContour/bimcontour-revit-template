using System.Collections.Generic;

namespace BimContour.Revit.Ui.Settings;

/// <summary>
///     UI state shared by every plugin window: window size/state and column widths.
///     Plugins derive from this and add their own settings.
/// </summary>
public class UiSettings
{
    /// <summary>
    ///     Last window size, restored on the next open.
    /// </summary>
    public double WindowWidth { get; set; } = 1800;

    public double WindowHeight { get; set; } = 600;

    public bool WindowIsMaximized { get; set; }

    /// <summary>
    ///     Column widths keyed by <c>"view.column header"</c> (e.g. <c>"Parameters.Значение"</c>),
    ///     populated only for the columns the user resized. The header (not the index) keeps a width
    ///     attached to its column when a column is inserted or reordered; a headerless column uses the
    ///     <c>#index</c> fallback of
    ///     <see cref="BimContour.Revit.Ui.Core.Settings.ColumnWidthsSchema.KeyFor" />.
    /// </summary>
    public Dictionary<string, double> ColumnWidths { get; set; } = new Dictionary<string, double>();

    /// <summary>
    ///     The version of the column-width schema the stored <see cref="ColumnWidths" /> were written
    ///     with, see <see cref="BimContour.Revit.Ui.Core.Settings.ColumnWidthsSchema.Version" />. A settings
    ///     file without this property reports <c>0</c>, and the persistence layer then clears the
    ///     widths once: the values of the previous schema are index keys and the 20-px
    ///     <c>ActualWidth</c> of never-measured grids, and cannot be told apart from user widths.
    /// </summary>
    public int ColumnWidthsVersion { get; set; }

    /// <summary>
    ///     Window size and maximized state remembered separately for each plugin tab, keyed by
    ///     <c>"tab:&lt;index&gt;"</c> (see <see cref="Services.WindowStatePersistence.AttachPerTab" />).
    /// </summary>
    public Dictionary<string, TabWindowState> TabWindowStates { get; set; } = new Dictionary<string, TabWindowState>();
}

/// <summary>
///     Window size and maximized state remembered for one plugin tab.
/// </summary>
public sealed class TabWindowState
{
    /// <summary>
    ///     The window width; for a maximized window, the restore (pre-maximize) width.
    /// </summary>
    public double Width { get; set; }

    /// <summary>
    ///     The window height; for a maximized window, the restore (pre-maximize) height.
    /// </summary>
    public double Height { get; set; }

    public bool IsMaximized { get; set; }
}
