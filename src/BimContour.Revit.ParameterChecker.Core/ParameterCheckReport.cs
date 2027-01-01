using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterChecker.Core;

/// <summary>Immutable result of checking a set of elements against one rule set.</summary>
public sealed class ParameterCheckReport
{
    /// <summary>Creates a report around the already ordered issue list.</summary>
    public ParameterCheckReport(int elementsChecked, IReadOnlyList<ParameterIssue> issues)
    {
        ElementsChecked = elementsChecked;
        Issues = issues;
    }

    /// <summary>How many element snapshots were checked.</summary>
    public int ElementsChecked { get; }

    /// <summary>The issues in deterministic order: element id, then parameter name and kind.</summary>
    public IReadOnlyList<ParameterIssue> Issues { get; }

    /// <summary>Total issues found.</summary>
    public int IssuesFound => Issues.Count;

    /// <summary>Number of missing required parameters.</summary>
    public int MissingCount => Issues.Count(issue => issue.Kind == ParameterIssueKind.Missing);

    /// <summary>Number of empty required parameters.</summary>
    public int EmptyCount => Issues.Count(issue => issue.Kind == ParameterIssueKind.Empty);

    /// <summary>Number of placeholder values found in any parameter.</summary>
    public int PlaceholderCount => Issues.Count(issue => issue.Kind == ParameterIssueKind.Placeholder);

    /// <summary>Whether the check found no issues.</summary>
    public bool IsClean => Issues.Count == 0;
}
