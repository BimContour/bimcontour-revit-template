using System;
using System.Diagnostics;
using System.IO;
using BimContour.Revit.Ui.Docs;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     Opens the localized project page or generates HTML for modules without a published page.
/// </summary>
public sealed class InstructionManager
{
    private static readonly DocsSiteGenerator Generator = new DocsSiteGenerator();

    // Capture the language in API context, including when this stamped UI loads after first Idling.
    private static bool _isRussian;

    static InstructionManager()
    {
        if (UiApplicationProvider.Current is { } current) CaptureLanguage(current);
        else UiApplicationProvider.Available += CaptureLanguage;
    }

    private static void CaptureLanguage(Autodesk.Revit.UI.UIApplication application)
    {
        UiApplicationProvider.Available -= CaptureLanguage;
        _isRussian = application.Application.Language == Autodesk.Revit.ApplicationServices.LanguageType.Russian;
    }

    private readonly Func<string> _pluginTitle;
    private readonly string _docsRoot;
    private readonly string _outputDirectory;

    /// <summary>
    ///     Creates the manager.
    /// </summary>
    /// <param name="pluginTitle">
    ///     Provides the localized plugin name shown in the site header. Read on every open:
    ///     plugins localize their DisplayName after the host starts.
    /// </param>
    /// <param name="docsRoot">The directory holding this plugin's <c>docs-for-user</c> markdown files.</param>
    public InstructionManager(Func<string> pluginTitle, string docsRoot)
    {
        _pluginTitle = pluginTitle ?? throw new ArgumentNullException(nameof(pluginTitle));
        _docsRoot = docsRoot ?? throw new ArgumentNullException(nameof(docsRoot));
        var pluginName = Path.GetFileName(docsRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        _outputDirectory = Path.Combine(BimContourPaths.ForPlugin(pluginName), "Docs");
    }

    /// <summary>
    ///     Opens help in the default browser.
    /// </summary>
    public void Open()
    {
        var page = InstructionPage.Resolve(_docsRoot, _isRussian);
        if (page is not null)
        {
            try
            {
                Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
                return;
            }
            catch (Exception)
            {
                // Use the packaged guide when Windows cannot launch the browser.
            }
        }

        try
        {
            var entryPage = Generator.Generate(_pluginTitle(), _docsRoot, _outputDirectory);
            Process.Start(new ProcessStartInfo(entryPage) { UseShellExecute = true });
        }
        catch
        {
            ShowSiteFolder();
        }
    }

    private void ShowSiteFolder()
    {
        try
        {
            // No browser or a failed generation: the generated pages remain readable from Explorer.
            Process.Start(new ProcessStartInfo(_outputDirectory) { UseShellExecute = true });
        }
        catch
        {
            // The plugin window must stay usable when neither the browser nor Explorer can open.
        }
    }
}
