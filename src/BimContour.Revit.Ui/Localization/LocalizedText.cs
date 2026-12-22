namespace BimContour.Revit.Ui.Localization;

/// <summary>
///     A piece of user-visible text in the two supported Revit UI languages. The plugins keep all
///     their localized strings as <see cref="LocalizedText"/> constants and resolve them once at
///     startup with <see cref="RevitLanguage.IsRussian"/>.
/// </summary>
public readonly struct LocalizedText
{
    /// <summary>
    ///     Initializes the two language variants.
    /// </summary>
    /// <param name="ru">The Russian variant.</param>
    /// <param name="en">The English variant.</param>
    public LocalizedText(string ru, string en)
    {
        Ru = ru ?? throw new ArgumentNullException(nameof(ru));
        En = en ?? throw new ArgumentNullException(nameof(en));
    }

    /// <summary>The Russian variant.</summary>
    public string Ru { get; }

    /// <summary>The English variant.</summary>
    public string En { get; }

    /// <summary>The variant for the session language.</summary>
    public string Resolve(bool isRussian) => isRussian ? Ru : En;
}
