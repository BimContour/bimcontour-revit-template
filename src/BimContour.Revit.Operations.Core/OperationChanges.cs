using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace BimContour.Revit.Operations.Core;

/// <summary>Kind of one proposed effect captured during a rollback preview.</summary>
public enum OperationChangeKind
{
    Changed,
    Added,
    Deleted,
    Skipped
}

/// <summary>Stable coverage labels of a change set.</summary>
public static class OperationChangeCoverage
{
    /// <summary>Every effect the operation can have is represented.</summary>
    public const string Complete = "complete";

    /// <summary>Direct effects are listed, but geometry/dependent effects are not evaluated.</summary>
    public const string Partial = "partial";

    /// <summary>The operation cannot describe its effects.</summary>
    public const string Unsupported = "unsupported";
}

/// <summary>
///     One proposed change with a stable target identity and the values observed before and after
///     the rollback-preview body ran. DisplayId is document-local and is for UI/export only.
/// </summary>
public sealed class OperationChange
{
    public OperationChangeKind Kind { get; set; }

    /// <summary>Stable target identity (for Revit a UniqueId); never a document-local element id.</summary>
    public string StableId { get; set; } = string.Empty;

    /// <summary>Document-local display id, empty for non-element targets.</summary>
    public string DisplayId { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public string TargetName { get; set; } = string.Empty;
    public string? Before { get; set; }
    public string? Proposed { get; set; }

    /// <summary>Stable reason code for a skipped target.</summary>
    public string? Reason { get; set; }
}

/// <summary>Normalized changed/added/deleted/skipped report shared by WPF, MCP and history.</summary>
public sealed class OperationChangeSet
{
    public List<OperationChange> Changes { get; set; } = new();

    /// <summary>One of <see cref="OperationChangeCoverage"/>.</summary>
    public string Coverage { get; set; } = OperationChangeCoverage.Complete;

    /// <summary>Human-readable limitations when coverage is partial.</summary>
    public List<string> Limitations { get; set; } = new();

    public int ChangedCount => Changes.Count(change => change.Kind == OperationChangeKind.Changed);
    public int AddedCount => Changes.Count(change => change.Kind == OperationChangeKind.Added);
    public int DeletedCount => Changes.Count(change => change.Kind == OperationChangeKind.Deleted);
    public int SkippedCount => Changes.Count(change => change.Kind == OperationChangeKind.Skipped);
    public bool HasIncompleteCoverage => !string.Equals(Coverage, OperationChangeCoverage.Complete, StringComparison.OrdinalIgnoreCase);

    public OperationChangeSet WithCoverage(string coverage, params string[] limitations)
    {
        Coverage = coverage ?? OperationChangeCoverage.Partial;
        Limitations = (limitations ?? Array.Empty<string>()).Where(item => !string.IsNullOrWhiteSpace(item)).ToList();
        return this;
    }
}

/// <summary>CSV/JSON export of a review's proposed changes.</summary>
public static class OperationChangeSetExporter
{
    /// <summary>Exports one row per change with stable identity, before/proposed values and reason.</summary>
    public static string ToCsv(OperationChangeSet changeSet)
    {
        if (changeSet is null) throw new ArgumentNullException(nameof(changeSet));
        var builder = new StringBuilder();
        builder.AppendLine("kind,stableId,displayId,targetType,targetName,before,proposed,reason");
        foreach (var change in changeSet.Changes)
        {
            builder.Append(Csv(change.Kind.ToString().ToLowerInvariant())).Append(',');
            builder.Append(Csv(change.StableId)).Append(',');
            builder.Append(Csv(change.DisplayId)).Append(',');
            builder.Append(Csv(change.TargetType)).Append(',');
            builder.Append(Csv(change.TargetName)).Append(',');
            builder.Append(Csv(change.Before)).Append(',');
            builder.Append(Csv(change.Proposed)).Append(',');
            builder.AppendLine(Csv(change.Reason));
        }
        return builder.ToString();
    }

    /// <summary>Exports the change set as JSON with counts and coverage.</summary>
    public static string ToJson(OperationChangeSet changeSet)
    {
        if (changeSet is null) throw new ArgumentNullException(nameof(changeSet));
        return JsonSerializer.Serialize(changeSet, OperationJson.Options);
    }

    /// <summary>Formats a nullable text cell as CSV, quoting commas, quotes and line breaks.</summary>
    public static string FormatCell(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value!.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string Csv(string? value) => FormatCell(value);
}
