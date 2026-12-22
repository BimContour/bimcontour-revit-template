namespace BimContour.Revit.Host.Settings;

/// <summary>
///     Host-level settings, persisted as JSON under
///     <c>C:\Users\Public\Documents\BimContour\Host\settings.json</c> via
///     <see cref="BimContour.Revit.Ui.Settings.JsonSettingsStore{T}"/>. The ribbon-settings choices
///     moved to the hot-reloadable <c>BimContour.Revit.RibbonSettings</c> module and are migrated
///     from the old fields of this file on its first start.
/// </summary>
public class HostSettings
{
    /// <summary>
    ///     Enables coloring of Revit's document tabs: every tab of one opened document gets the same
    ///     color (8-tone palette by document order). Read once at host startup; to switch off, set
    ///     <c>"TabColorizerEnabled": false</c> in the settings file and restart Revit.
    /// </summary>
    public bool TabColorizerEnabled { get; set; } = true;
}
