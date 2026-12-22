namespace IconService;

/// <summary>
///     Root of an <c>icons.json</c> manifest that declares which icons a plugin needs.
/// </summary>
public sealed class IconManifest
{
    /// <summary>Directory (relative to the manifest) where generated files are written. Defaults to <c>Resources/Icons</c>.</summary>
    public string? OutputDir { get; set; }

    /// <summary>Default glyph fill colour for all icons, e.g. <c>#1E1E1E</c>.</summary>
    public string? Color { get; set; }

    public List<IconEntry> Icons { get; set; } = new();
}

public sealed class IconEntry
{
    /// <summary>Logical name, used only for logging and grouping.</summary>
    public string Name { get; set; } = "";

    /// <summary>Material Design Icons symbol name, e.g. <c>cube-outline</c>.</summary>
    public string Symbol { get; set; } = "";

    /// <summary>Optional per-icon fill colour, overrides <see cref="IconManifest.Color"/>.</summary>
    public string? Color { get; set; }

    public List<IconOutput> Outputs { get; set; } = new();
}

public sealed class IconOutput
{
    /// <summary>Exact output file name, e.g. <c>RibbonIcon16.png</c> or <c>warning_48.ico</c>.</summary>
    public string File { get; set; } = "";

    /// <summary>Render size in pixels (square).</summary>
    public int Size { get; set; }

    /// <summary><c>png</c> or <c>ico</c>.</summary>
    public string Format { get; set; } = "png";
}
