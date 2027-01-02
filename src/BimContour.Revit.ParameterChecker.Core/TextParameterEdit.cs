using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.ParameterChecker.Core;

/// <summary>Typed input of the reference text-parameter write operation.</summary>
public sealed class SetTextParameterInput
{
    [OperationInput(Required = true, Description = "Positive, unique Revit element ids to update in the active document.")]
    public long[] ElementIds { get; set; } = Array.Empty<long>();

    [OperationInput(Required = true, Description = "Visible name of a writable text parameter, for example Mark.")]
    public string ParameterName { get; set; } = string.Empty;

    [OperationInput(Required = true, Description = "New text value. An empty string clears the parameter.")]
    public string Value { get; set; } = string.Empty;

    [OperationInput(Description = "Optional stable target ids (Revit UniqueId) excluded after review.")]
    public string[] ExcludedUniqueIds { get; set; } = Array.Empty<string>();

    [OperationInput(Description = "Preflight policy when a target is blocked: abort (default), skip or review.")]
    [OperationAllowedValues("abort", "skip", "review")]
    public string ConflictPolicy { get; set; } = "abort";
}

/// <summary>Stable outcome names of one element in the reference write operation.</summary>
public static class TextParameterOutcome
{
    public const string Changed = "changed";
    public const string Unchanged = "unchanged";
    public const string Skipped = "skipped";
}

/// <summary>Stable reason codes of a skipped or unchanged element.</summary>
public static class TextParameterReason
{
    public const string NotFound = "element_not_found";
    public const string ParameterNotFound = "parameter_not_found";
    public const string ReadOnly = "read_only";
    public const string NotText = "not_text";
    public const string SetRejected = "set_rejected";
    public const string SetFailed = "set_failed";
}

/// <summary>One element's report inside <see cref="SetTextParameterResult"/>.</summary>
public sealed class TextParameterChange
{
    public long ElementId { get; set; }
    public string UniqueId { get; set; } = string.Empty;
    public string ElementLabel { get; set; } = string.Empty;
    public string ParameterName { get; set; } = string.Empty;
    public string Outcome { get; set; } = TextParameterOutcome.Skipped;
    public string? Reason { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
}

/// <summary>Typed result returned to the ribbon, tests and the MCP envelope.</summary>
public sealed class SetTextParameterResult
{
    public int Requested { get; set; }
    public int Changed { get; set; }
    public int Unchanged { get; set; }
    public int Skipped { get; set; }
    public List<TextParameterChange> Changes { get; set; } = new();
}

/// <summary>Pure validation rules shared by the ribbon adapter, direct tests and MCP schema binding.</summary>
public static class TextParameterEditRules
{
    public const int MaxElements = 10000;
    public const int MaxParameterNameLength = 255;
    public const int MaxValueLength = 32000;

    public static OperationValidationResult Validate(SetTextParameterInput? input)
    {
        if (input is null) return OperationValidationResult.Invalid("input", "Input is required.");
        var issues = new List<OperationValidationIssue>();
        var ids = input.ElementIds ?? Array.Empty<long>();
        if (ids.Length == 0) issues.Add(new OperationValidationIssue("At least one element id is required.", "elementIds"));
        if (ids.Length > MaxElements)
            issues.Add(new OperationValidationIssue("At most " + MaxElements + " elements are supported per call.", "elementIds"));
        if (ids.Any(id => id <= 0))
            issues.Add(new OperationValidationIssue("Element ids must be positive integers.", "elementIds"));
        if (ids.Distinct().Count() != ids.Length)
            issues.Add(new OperationValidationIssue("Element ids must not contain duplicates.", "elementIds"));

        var name = input.ParameterName ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            issues.Add(new OperationValidationIssue("Parameter name is required.", "parameterName"));
        else if (name.Trim().Length > MaxParameterNameLength)
            issues.Add(new OperationValidationIssue("Parameter name is too long.", "parameterName"));

        if (input.Value is null)
            issues.Add(new OperationValidationIssue("Value is required; use an empty string to clear the parameter.", "value"));
        else if (input.Value.Length > MaxValueLength)
            issues.Add(new OperationValidationIssue("Value is too long.", "value"));

        var excluded = input.ExcludedUniqueIds ?? Array.Empty<string>();
        if (excluded.Length > MaxElements)
            issues.Add(new OperationValidationIssue("Too many excluded targets.", "excludedUniqueIds"));
        if (excluded.Any(string.IsNullOrWhiteSpace))
            issues.Add(new OperationValidationIssue("Excluded target ids must not be empty.", "excludedUniqueIds"));
        if (!IsPolicy(input.ConflictPolicy))
            issues.Add(new OperationValidationIssue("Conflict policy must be abort, skip or review.", "conflictPolicy"));

        return issues.Count == 0 ? OperationValidationResult.Success : OperationValidationResult.Failure(issues);
    }

    public static bool IsPolicy(string? value)
        => string.Equals(value, "abort", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value, "skip", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value, "review", StringComparison.OrdinalIgnoreCase);
}
