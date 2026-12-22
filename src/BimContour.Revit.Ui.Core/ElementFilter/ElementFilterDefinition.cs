using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Ui.Core.ElementFilter;

/// <summary>
///     A portable element filter: <c>BuiltInCategory</c> names such as <c>OST_Walls</c> and parameter
///     rules combined by <see cref="Logic" />. Keys and rules carry no element ids, so a definition
///     stays valid across documents. An empty definition carries no restriction.
/// </summary>
public sealed class ElementFilterDefinition
{
    public ElementFilterDefinition(
        IReadOnlyList<string> categoryKeys,
        IReadOnlyList<ParameterEqualityRule> rules,
        ElementFilterLogic logic = ElementFilterLogic.And)
    {
        if (categoryKeys is null) throw new ArgumentNullException(nameof(categoryKeys));
        if (rules is null) throw new ArgumentNullException(nameof(rules));
        if (categoryKeys.Any(key => key is null))
            throw new ArgumentException("Category keys cannot contain null entries", nameof(categoryKeys));
        if (rules.Any(rule => rule is null))
            throw new ArgumentException("Rules cannot contain null entries", nameof(rules));

        CategoryKeys = categoryKeys.ToArray();
        Rules = rules.ToArray();
        Logic = logic;
    }

    public ElementFilterLogic Logic { get; }

    /// <summary>The category keys the filter accepts; empty means any category.</summary>
    public IReadOnlyList<string> CategoryKeys { get; }

    /// <summary>The parameter rules the filter applies; empty means no parameter restriction.</summary>
    public IReadOnlyList<ParameterEqualityRule> Rules { get; }

    /// <summary><see langword="true" /> when the definition has neither categories nor rules.</summary>
    public bool IsEmpty => CategoryKeys.Count == 0 && Rules.Count == 0;

    /// <summary>A definition that restricts nothing.</summary>
    public static ElementFilterDefinition Empty { get; } =
        new(Array.Empty<string>(), Array.Empty<ParameterEqualityRule>());

    /// <summary>Creates an independent copy: new collections and cloned rules.</summary>
    public ElementFilterDefinition Clone()
    {
        var clonedRules = Rules.Select(rule => rule.Clone()).ToArray();
        return new ElementFilterDefinition(CategoryKeys, clonedRules, Logic);
    }
}
