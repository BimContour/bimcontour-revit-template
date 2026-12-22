using System;
using System.Diagnostics;
using System.IO;
using BimContour.Revit.Ui.Docs;

namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     Opens the plugin's «Инструкция» in the default browser: generates a static HTML site from the
///     plugin's docs-for-user markdown folder into the plugin's data folder and launches its entry
///     page. The site is regenerated on every open, so updated docs apply without restarting Revit.
/// </summary>
public sealed class InstructionManager
{
    private static readonly DocsSiteGenerator Generator = new DocsSiteGenerator();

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
    ///     Generates the docs site and opens its entry page in the default browser.
    /// </summary>
    public void Open()
    {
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
