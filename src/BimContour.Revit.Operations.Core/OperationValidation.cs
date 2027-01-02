using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Operations.Core;

/// <summary>One reason a typed input cannot be executed.</summary>
public sealed class OperationValidationIssue
{
    /// <summary>Creates a validation issue.</summary>
    /// <param name="message">Human-readable explanation.</param>
    /// <param name="field">The invalid input property, when the issue concerns one.</param>
    /// <param name="code">Stable issue code, <c>invalid_argument</c> by default.</param>
    public OperationValidationIssue(string message, string? field = null, string code = "invalid_argument")
    {
        Message = string.IsNullOrWhiteSpace(message) ? "The argument is invalid." : message;
        Field = string.IsNullOrWhiteSpace(field) ? null : field;
        Code = string.IsNullOrWhiteSpace(code) ? "invalid_argument" : code;
    }

    public string Code { get; }
    public string? Field { get; }
    public string Message { get; }
}

/// <summary>Result of typed input validation and JSON input binding.</summary>
public sealed class OperationValidationResult
{
    private static readonly OperationValidationIssue[] NoIssues = Array.Empty<OperationValidationIssue>();

    private OperationValidationResult(IReadOnlyList<OperationValidationIssue> issues) => Issues = issues;

    /// <summary>A successful validation.</summary>
    public static OperationValidationResult Success { get; } = new(NoIssues);

    /// <summary>Whether no issue was reported.</summary>
    public bool IsValid => Issues.Count == 0;

    /// <summary>The reported issues.</summary>
    public IReadOnlyList<OperationValidationIssue> Issues { get; }

    /// <summary>Creates a failed result.</summary>
    public static OperationValidationResult Failure(params OperationValidationIssue[] issues)
        => new((issues ?? Array.Empty<OperationValidationIssue>()).Where(issue => issue is not null).ToArray());

    /// <summary>Creates a failed result from an enumerable.</summary>
    public static OperationValidationResult Failure(IEnumerable<OperationValidationIssue> issues)
        => new((issues ?? throw new ArgumentNullException(nameof(issues))).Where(issue => issue is not null).ToList().AsReadOnly());

    /// <summary>Creates a failed result with one issue.</summary>
    public static OperationValidationResult Invalid(string field, string message, string code = "invalid_argument")
        => Failure(new OperationValidationIssue(message, field, code));

    /// <summary>Combines two validation results.</summary>
    public static OperationValidationResult Combine(OperationValidationResult left, OperationValidationResult right)
    {
        if (left is null) return right ?? Success;
        if (right is null || right.IsValid) return left;
        if (left.IsValid) return right;
        return Failure(left.Issues.Concat(right.Issues));
    }

    /// <summary>A compact summary for an error message.</summary>
    public string Describe()
        => string.Join("; ", Issues.Select(issue =>
            string.IsNullOrEmpty(issue.Field) ? issue.Message : issue.Field + ": " + issue.Message));
}

/// <summary>Context passed to the typed validation callback.</summary>
public sealed class OperationValidationContext
{
    /// <summary>Creates the validation context.</summary>
    /// <param name="source">The intended entry point.</param>
    /// <param name="preview">Whether the intended call is a preview.</param>
    public OperationValidationContext(OperationInvocationSource source, bool preview = false)
    {
        Source = source;
        Preview = preview;
    }

    public OperationInvocationSource Source { get; }
    public bool Preview { get; }
}
