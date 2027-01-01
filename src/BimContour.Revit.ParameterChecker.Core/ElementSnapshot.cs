using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterChecker.Core;

/// <summary>
///     Revit-free snapshot of one element: stable identity for reporting and selection plus the
///     parameters the checker may inspect. The Revit adapter creates it; Core tests construct it
///     directly.
/// </summary>
public sealed class ElementSnapshot
{
    /// <summary>Creates an immutable element snapshot.</summary>
    /// <param name="id">The document-local element id.</param>
    /// <param name="uniqueId">The stable Revit unique id.</param>
    /// <param name="label">A display label, usually the element name or type name.</param>
    /// <param name="category">The visible category name, or an empty string.</param>
    /// <param name="parameters">The parameters read from the element.</param>
    public ElementSnapshot(
        long id,
        string? uniqueId,
        string? label,
        string? category,
        IEnumerable<ParameterObservation>? parameters)
    {
        Id = id;
        UniqueId = uniqueId ?? string.Empty;
        Label = label ?? string.Empty;
        Category = category ?? string.Empty;
        Parameters = Array.AsReadOnly((parameters ?? Enumerable.Empty<ParameterObservation>()).ToArray());
    }

    /// <summary>The document-local element id.</summary>
    public long Id { get; }

    /// <summary>The stable Revit unique id.</summary>
    public string UniqueId { get; }

    /// <summary>The display label shown in the results table.</summary>
    public string Label { get; }

    /// <summary>The visible category name.</summary>
    public string Category { get; }

    /// <summary>The parameters in the order the adapter read them.</summary>
    public IReadOnlyList<ParameterObservation> Parameters { get; }
}
