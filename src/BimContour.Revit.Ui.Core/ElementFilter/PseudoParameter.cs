using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Ui.Core.ElementFilter;

/// <summary>
///     The catalog of filter names computed instead of read from a Revit parameter: element and type
///     ids, group membership, geometry bounds and MEP context. The English name is the canonical
///     identifier persisted in definitions; the Russian alias is the name the UI shows. Computing the
///     values is the Revit adapter's job.
/// </summary>
public static class PseudoParameter
{
    public const string Id = "ID";
    public const string TypeId = "TypeID";
    public const string Group = "Group";
    public const string Curtain = "Curtain";
    public const string Nested = "Nested";
    public const string BottomZ = "BottomZ";
    public const string TopZ = "TopZ";
    public const string InMepSystem = "InMEPSystem";
    public const string Name = "Name";
    public const string Category = "Category";

    /// <summary>Every pseudo parameter with its canonical English name and Russian alias.</summary>
    public static IReadOnlyList<PseudoParameterName> Catalog { get; } =
    [
        new(Id, "ИД"),
        new(TypeId, "ИД типа"),
        new(Group, "Группа"),
        new(Curtain, "Витражи"),
        new(Nested, "Вложенное"),
        new(BottomZ, "Низ Z"),
        new(TopZ, "Верх Z"),
        new(InMepSystem, "В МЕР-системе"),
        new(Name, "Имя"),
        new(Category, "Категория")
    ];

    /// <summary>
    ///     Tells whether <paramref name="name" /> is a pseudo parameter in English or Russian. Pass
    ///     <see cref="StringComparison.OrdinalIgnoreCase" /> (the default) for the case-insensitive
    ///     comparison the filter UI relies on.
    /// </summary>
    public static bool IsPseudoName(string? name, StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;

        return Catalog.Any(parameter => parameter.Matches(name, comparison));
    }
}

/// <summary>
///     One pseudo parameter: the canonical English name stored in definitions plus the localized
///     names the filter resolves.
/// </summary>
public sealed class PseudoParameterName
{
    public PseudoParameterName(string canonicalName, params string[] aliases)
    {
        if (string.IsNullOrWhiteSpace(canonicalName))
            throw new ArgumentException("The canonical name is required", nameof(canonicalName));

        CanonicalName = canonicalName;
        Aliases = aliases?.Where(alias => !string.IsNullOrWhiteSpace(alias)).ToArray() ?? Array.Empty<string>();
    }

    public string CanonicalName { get; }

    public IReadOnlyList<string> Aliases { get; }

    /// <summary>Compares a name with the canonical name and every alias.</summary>
    public bool Matches(string? name, StringComparison comparison)
    {
        if (name is null) return false;
        if (string.Equals(CanonicalName, name, comparison)) return true;

        return Aliases.Any(alias => string.Equals(alias, name, comparison));
    }
}
