using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterChecker.Core;

/// <summary>
///     Pure, read-only parameter checks: required parameters must exist with a non-empty value, and
///     non-empty values equal to configured placeholder tokens are reported for any parameter. The
///     engine has no Revit dependency so the ribbon window and the MCP skill share the exact logic.
/// </summary>
public sealed class ParameterCheckEngine
{
    /// <summary>Checks <paramref name="elements"/> without modifying either the snapshots or the rules.</summary>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public ParameterCheckReport Check(IEnumerable<ElementSnapshot> elements, ParameterCheckRules rules)
    {
        if (elements is null) throw new ArgumentNullException(nameof(elements));
        if (rules is null) throw new ArgumentNullException(nameof(rules));

        var placeholders = new HashSet<string>(rules.PlaceholderValues, StringComparer.OrdinalIgnoreCase);
        var issues = new List<ParameterIssue>();
        var seenIssues = new HashSet<string>(StringComparer.Ordinal);
        var checkedElements = 0;

        foreach (var element in elements)
        {
            checkedElements++;
            foreach (var required in rules.RequiredParameters)
            {
                var matches = element.Parameters
                    .Where(parameter => string.Equals(parameter.Name, required, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (matches.Count == 0)
                {
                    AddIssue(issues, seenIssues, new ParameterIssue(element, ParameterIssueKind.Missing, required, null));
                }
                else if (matches.All(parameter => string.IsNullOrWhiteSpace(parameter.Value)))
                {
                    AddIssue(issues, seenIssues, new ParameterIssue(element, ParameterIssueKind.Empty, matches[0].Name, matches[0].Value));
                }
            }

            if (placeholders.Count == 0) continue;
            foreach (var parameter in element.Parameters)
            {
                if (string.IsNullOrWhiteSpace(parameter.Value)) continue;
                var trimmed = parameter.Value.Trim();
                if (!placeholders.Contains(trimmed)) continue;

                AddIssue(issues, seenIssues, new ParameterIssue(element, ParameterIssueKind.Placeholder, parameter.Name, trimmed));
            }
        }

        var ordered = issues
            .OrderBy(issue => issue.Element.Id)
            .ThenBy(issue => issue.ParameterName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(issue => issue.Kind)
            .ToList();
        return new ParameterCheckReport(checkedElements, ordered.AsReadOnly());
    }

    private static void AddIssue(
        ICollection<ParameterIssue> issues,
        ISet<string> seen,
        ParameterIssue issue)
    {
        var key = issue.Element.Id + "|" + issue.Kind + "|" + issue.ParameterName.ToUpperInvariant();
        if (seen.Add(key)) issues.Add(issue);
    }
}
