using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.ParameterChecker;

/// <summary>Persisted window geometry and read-only check rules of the ParameterChecker module.</summary>
public sealed class AppSettings : UiSettings
{
    public const string DefaultRequiredParameters = "Mark";
    public const string DefaultPlaceholderValues = "TBD\nTODO\n???";

    public AppSettings()
    {
        WindowWidth = 1180;
        WindowHeight = 720;
    }

    /// <summary>Required parameter names, one per line or separated by semicolons.</summary>
    public string RequiredParameters { get; set; } = DefaultRequiredParameters;

    /// <summary>Placeholder tokens matched against any non-empty parameter value.</summary>
    public string PlaceholderValues { get; set; } = DefaultPlaceholderValues;

    /// <summary>Fills values missing from an older or hand-edited settings file.</summary>
    public static AppSettings Normalize(AppSettings settings)
    {
        settings.RequiredParameters ??= DefaultRequiredParameters;
        settings.PlaceholderValues ??= DefaultPlaceholderValues;
        settings.ColumnWidths ??= new Dictionary<string, double>();
        settings.TabWindowStates ??= new Dictionary<string, TabWindowState>();
        return settings;
    }
}
