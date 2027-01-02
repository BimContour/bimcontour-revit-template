using System;

namespace BimContour.Revit.Operations.Core;

/// <summary>
///     Stable identifier of an operation. The canonical form is lower-case ASCII with dot, dash or
///     underscore separators, for example <c>parameterchecker.set_text_parameter</c>. The value is
///     the routing key across the ribbon, tests and MCP, so it must not change with a UI label or a
///     module build stamp.
/// </summary>
public readonly struct OperationId : IEquatable<OperationId>, IComparable<OperationId>
{
    private readonly string? _value;

    private OperationId(string value) => _value = value;

    /// <summary>The canonical identifier text.</summary>
    public string Value => _value ?? throw new InvalidOperationException("An uninitialized OperationId has no value.");

    /// <summary>Parses and validates an operation identifier.</summary>
    /// <param name="value">The canonical identifier.</param>
    /// <exception cref="ArgumentException">The text is not a valid operation identifier.</exception>
    public static OperationId Parse(string? value)
    {
        if (!TryParse(value, out var id))
            throw new ArgumentException(
                "An operation id must be 1-128 lower-case ASCII letters, digits, dots, dashes or underscores and start and end with a letter or digit.",
                nameof(value));
        return id;
    }

    /// <summary>Validates an operation identifier without throwing.</summary>
    /// <param name="value">The candidate text.</param>
    /// <param name="id">The parsed identifier on success.</param>
    public static bool TryParse(string? value, out OperationId id)
    {
        id = default;
        if (string.IsNullOrEmpty(value) || value!.Length > 128) return false;

        var first = value[0];
        var last = value[value.Length - 1];
        if (!IsAlphaNumeric(first) || !IsAlphaNumeric(last)) return false;

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (IsAlphaNumeric(c) || c == '.' || c == '-' || c == '_') continue;
            return false;
        }

        id = new OperationId(value);
        return true;
    }

    /// <inheritdoc />
    public bool Equals(OperationId other) => string.Equals(_value, other._value, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is OperationId other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _value is null ? 0 : StringComparer.Ordinal.GetHashCode(_value);

    /// <inheritdoc />
    public int CompareTo(OperationId other) => string.CompareOrdinal(_value, other._value);

    /// <summary>The canonical identifier text.</summary>
    public override string ToString() => _value ?? string.Empty;

    /// <summary>Value equality.</summary>
    public static bool operator ==(OperationId left, OperationId right) => left.Equals(right);

    /// <summary>Value inequality.</summary>
    public static bool operator !=(OperationId left, OperationId right) => !left.Equals(right);

    private static bool IsAlphaNumeric(char c) => c is >= 'a' and <= 'z' or >= '0' and <= '9';
}

/// <summary>Whether an operation only reads the model or owns a model-changing transaction.</summary>
public enum OperationKind
{
    /// <summary>No transaction and no model change.</summary>
    ReadOnly,

    /// <summary>The dispatcher starts, commits or rolls back one transaction around the operation.</summary>
    ModelWrite
}

/// <summary>Where an operation was invoked from.</summary>
public enum OperationInvocationSource
{
    /// <summary>A direct call from a test or another module.</summary>
    Test,

    /// <summary>A ribbon entry point with the shared progress window.</summary>
    Ribbon,

    /// <summary>An explicitly exposed MCP tool.</summary>
    Mcp
}

/// <summary>Immutable description of an operation, shared by every entry point.</summary>
public sealed class OperationMetadata
{
    /// <summary>Creates operation metadata.</summary>
    /// <param name="id">Stable operation identifier.</param>
    /// <param name="title">Short human-readable title.</param>
    /// <param name="description">Human-readable explanation, localizable by the owning module.</param>
    /// <param name="kind">Whether the operation writes the model.</param>
    /// <param name="requiresDocument">Whether the dispatcher must refuse the call without an active document.</param>
    public OperationMetadata(
        OperationId id,
        string title,
        string description,
        OperationKind kind,
        bool requiresDocument = true)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("An operation title is required.", nameof(title));
        Id = id;
        Title = title.Trim();
        Description = description ?? string.Empty;
        Kind = kind;
        RequiresDocument = requiresDocument || kind == OperationKind.ModelWrite;
    }

    /// <summary>Stable routing identifier.</summary>
    public OperationId Id { get; }

    /// <summary>Short title for progress and tool lists.</summary>
    public string Title { get; }

    /// <summary>Explanatory text.</summary>
    public string Description { get; }

    /// <summary>Read-only or model-writing operation.</summary>
    public OperationKind Kind { get; }

    /// <summary>Whether an active document is required. Model writes always require one.</summary>
    public bool RequiresDocument { get; }

    /// <summary>Whether this operation needs a transaction owned by the shared dispatcher.</summary>
    public bool IsModelWrite => Kind == OperationKind.ModelWrite;
}
