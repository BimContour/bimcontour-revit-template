namespace BimContour.Revit.Ui.Windows;

/// <summary>
///     A snapshot of one modeless window registered by a plugin. Hidden windows are intentionally kept
///     by <see cref="PluginWindow"/> for the whole Revit session; <see cref="IsVisible"/> separates the
///     windows currently on screen from those waiting to be reopened.
/// </summary>
public sealed class ModelessWindowInfo
{
    internal ModelessWindowInfo(
        string title,
        string typeName,
        string assemblyName,
        string assemblyVersion,
        string moduleName,
        bool isVisible,
        bool isLoaded)
    {
        Title = title;
        TypeName = typeName;
        AssemblyName = assemblyName;
        AssemblyVersion = assemblyVersion;
        ModuleName = moduleName;
        IsVisible = isVisible;
        IsLoaded = isLoaded;
    }

    /// <summary>The window title, localized by its module.</summary>
    public string Title { get; }

    /// <summary>The full WPF type name of the window.</summary>
    public string TypeName { get; }

    /// <summary>The simple assembly name of the module build that created the window.</summary>
    public string AssemblyName { get; }

    /// <summary>The assembly version of that build, including the dev stamp in Debug.</summary>
    public string AssemblyVersion { get; }

    /// <summary>The module root name (the assembly name without a numeric dev stamp).</summary>
    public string ModuleName { get; }

    /// <summary>Whether the window is currently visible on screen.</summary>
    public bool IsVisible { get; }

    /// <summary>Whether WPF has finished loading the window.</summary>
    public bool IsLoaded { get; }
}
