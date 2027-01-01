using System.Globalization;
using BimContour.Revit.ParameterChecker.Core;

namespace BimContour.Revit.ParameterChecker.ViewModels;

/// <summary>One immutable issue row of the localized results table.</summary>
public sealed class ParameterCheckRow
{
    internal ParameterCheckRow(ParameterIssue issue, string issueText, string valueText)
    {
        ElementId = issue.Element.Id;
        UniqueId = issue.Element.UniqueId;
        Category = issue.Element.Category;
        ElementLabel = issue.Element.Label;
        ParameterName = issue.ParameterName;
        IssueKind = issue.Kind;
        IssueText = issueText;
        ValueText = valueText;
    }

    public long ElementId { get; }

    public string UniqueId { get; }

    public string Category { get; }

    public string ElementLabel { get; }

    public string ElementIdText => ElementId.ToString(CultureInfo.InvariantCulture);

    public string ParameterName { get; }

    public ParameterIssueKind IssueKind { get; }

    public string IssueText { get; }

    public string ValueText { get; }
}
