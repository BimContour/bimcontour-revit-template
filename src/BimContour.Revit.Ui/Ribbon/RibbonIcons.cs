namespace BimContour.Revit.Ui.Ribbon;

/// <summary>
///     Pack URIs of the standard ribbon icon resources of a plugin assembly. Every module ships
///     <c>Resources/Icons/RibbonIcon16.png</c> and <c>RibbonIcon32.png</c>; the URIs are derived from
///     the declaring assembly of the command instead of hardcoding the assembly name per module.
/// </summary>
public static class RibbonIcons
{
    /// <summary>The small (16px) and large (32px) ribbon icons of the assembly that declares <typeparamref name="T"/>.</summary>
    public static RibbonIconSet For<T>()
    {
        var assemblyName = AssemblyNameOf<T>();
        return new RibbonIconSet(
            $"/{assemblyName};component/Resources/Icons/RibbonIcon16.png",
            $"/{assemblyName};component/Resources/Icons/RibbonIcon32.png");
    }

    private static string AssemblyNameOf<T>()
    {
        var name = typeof(T).Assembly.GetName().Name;
        return name ?? throw new InvalidOperationException($"The assembly of {typeof(T).FullName} has no simple name.");
    }
}

/// <summary>A pair of ribbon icon pack URIs.</summary>
public readonly struct RibbonIconSet
{
    /// <summary>
    ///     Initializes the pair of icon URIs.
    /// </summary>
    /// <param name="small">The 16px icon URI for <c>SetImage</c>.</param>
    /// <param name="large">The 32px icon URI for <c>SetLargeImage</c>.</param>
    public RibbonIconSet(string small, string large)
    {
        Small = small ?? throw new ArgumentNullException(nameof(small));
        Large = large ?? throw new ArgumentNullException(nameof(large));
    }

    /// <summary>The 16px icon URI for <c>SetImage</c>.</summary>
    public string Small { get; }

    /// <summary>The 32px icon URI for <c>SetLargeImage</c>.</summary>
    public string Large { get; }
}
