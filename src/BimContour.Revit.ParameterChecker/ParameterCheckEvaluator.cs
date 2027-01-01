using System.Globalization;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterChecker.Core;

namespace BimContour.Revit.ParameterChecker;

/// <summary>The complete result of one read-only check, including ids that no longer exist.</summary>
internal sealed class ParameterCheckRun
{
    public ParameterCheckRun(
        string documentTitle,
        string? documentKey,
        ParameterCheckReport report,
        IReadOnlyList<long> missingElementIds)
    {
        DocumentTitle = documentTitle;
        DocumentKey = documentKey;
        Report = report;
        MissingElementIds = missingElementIds;
    }

    public string DocumentTitle { get; }

    public string? DocumentKey { get; }

    public ParameterCheckReport Report { get; }

    public IReadOnlyList<long> MissingElementIds { get; }
}

/// <summary>
///     Revit adapter shared by the ribbon window and the MCP skill. It reads parameters into Core
///     snapshots, resolves the Mark alias for any Revit UI language and delegates every rule decision
///     to <see cref="ParameterCheckEngine"/>. Nothing in this class starts a transaction or writes.
/// </summary>
internal static class ParameterCheckEvaluator
{
    private static readonly ParameterCheckEngine Engine = new();

    public static ParameterCheckRules ResolveRules(ParameterCheckRules rules)
    {
        if (rules is null) throw new ArgumentNullException(nameof(rules));

        var required = rules.RequiredParameters.Select(ResolveRequiredName).ToList();
        return ParameterCheckRules.Create(required, rules.PlaceholderValues);
    }

    public static ParameterCheckRun Check(Document document, IEnumerable<ElementId> elementIds, ParameterCheckRules rules)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (elementIds is null) throw new ArgumentNullException(nameof(elementIds));

        var seenIds = new HashSet<long>();
        var snapshots = new List<ElementSnapshot>();
        var missing = new List<long>();
        foreach (var id in elementIds)
        {
            var numericId = RevitIdCompat.ToInt64(id);
            if (!seenIds.Add(numericId)) continue;

            var element = document.GetElement(id);
            if (element is null)
            {
                missing.Add(numericId);
                continue;
            }

            snapshots.Add(Capture(element));
        }

        var report = Engine.Check(snapshots, ResolveRules(rules));
        return new ParameterCheckRun(document.Title, DocumentIdentityKey(document), report, missing);
    }

    private static ElementSnapshot Capture(Element element)
    {
        var observations = new List<ParameterObservation>();
        foreach (Parameter parameter in element.Parameters)
        {
            try
            {
                var name = parameter.Definition?.Name;
                if (string.IsNullOrWhiteSpace(name)) continue;
                observations.Add(new ParameterObservation(name!, ReadValue(parameter)));
            }
            catch
            {
                // A single unreadable parameter must not abort a read-only check of the whole element.
            }
        }

        var id = RevitIdCompat.ToInt64(element.Id);
        string label;
        try
        {
            label = element.Name;
        }
        catch
        {
            label = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(label)) label = "Element " + id.ToString(CultureInfo.InvariantCulture);

        string category;
        string uniqueId;
        try
        {
            category = element.Category?.Name ?? string.Empty;
        }
        catch
        {
            category = string.Empty;
        }

        try
        {
            uniqueId = element.UniqueId;
        }
        catch
        {
            uniqueId = string.Empty;
        }

        return new ElementSnapshot(id, uniqueId, label, category, observations);
    }

    private static string ReadValue(Parameter parameter)
    {
        try
        {
            if (!parameter.HasValue) return string.Empty;
            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return parameter.AsString() ?? string.Empty;
                case StorageType.Integer:
                    return NonEmpty(parameter.AsValueString())
                           ?? parameter.AsInteger().ToString(CultureInfo.InvariantCulture);
                case StorageType.Double:
                    return NonEmpty(parameter.AsValueString())
                           ?? parameter.AsDouble().ToString("R", CultureInfo.InvariantCulture);
                case StorageType.ElementId:
                    var formatted = NonEmpty(parameter.AsValueString());
                    if (formatted is not null) return formatted;
                    var value = parameter.AsElementId();
                    return value is null ? string.Empty : RevitIdCompat.ToInt64(value).ToString(CultureInfo.InvariantCulture);
                default:
                    return NonEmpty(parameter.AsValueString()) ?? string.Empty;
            }
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? NonEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static string ResolveRequiredName(string name)
    {
        // Mark is the one friendly alias: its localized visible name differs in a Russian Revit,
        // while users naturally type the canonical English name shown in the settings editor.
        if (!string.Equals(name.Trim(), "Mark", StringComparison.OrdinalIgnoreCase)) return name;

        try
        {
            var localized = LabelUtils.GetLabelFor(BuiltInParameter.ALL_MODEL_MARK);
            return string.IsNullOrWhiteSpace(localized) ? name : localized;
        }
        catch
        {
            return name;
        }
    }

    private static string? DocumentIdentityKey(Document document)
    {
        try
        {
            return document.PathName + "|" + document.Title;
        }
        catch
        {
            return null;
        }
    }
}
