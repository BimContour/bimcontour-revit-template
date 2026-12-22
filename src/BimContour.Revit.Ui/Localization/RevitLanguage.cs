using Autodesk.Revit.UI;
using LanguageType = Autodesk.Revit.ApplicationServices.LanguageType;

namespace BimContour.Revit.Ui.Localization;

/// <summary>
///     Helpers for the Revit session language. The plugins support two UI languages and resolve
///     their <see cref="LocalizedText"/> constants against this flag.
/// </summary>
public static class RevitLanguage
{
    /// <summary>True when the session UI language is Russian.</summary>
    public static bool IsRussian(this UIControlledApplication application) =>
        application.ControlledApplication.Language == LanguageType.Russian;
}
