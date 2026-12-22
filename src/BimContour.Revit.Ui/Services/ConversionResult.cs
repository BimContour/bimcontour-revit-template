namespace BimContour.Revit.Ui.Services;

/// <summary>
///     The kind of write a <see cref="ConversionResult" /> instructs the caller to perform on the
///     target parameter.
/// </summary>
public enum WriteKind
{
    /// <summary>Write <see cref="ConversionResult.Value" /> with the matching typed <c>Set</c>.</summary>
    TypedValue,

    /// <summary>
    ///     Write <see cref="ConversionResult.Value" /> — the normalized text — with
    ///     <c>SetValueString</c>, letting Revit parse it.
    /// </summary>
    SetValueString,

    /// <summary>The value cannot be converted; <see cref="ConversionResult.Reason" /> explains.</summary>
    Fail
}

/// <summary>
///     The outcome of a parameter value conversion: the write instruction with its value, or the
///     failure reason.
/// </summary>
public sealed class ConversionResult
{
    public ConversionResult(WriteKind kind, object? value, string? reason, bool rescaled = false)
    {
        Kind = kind;
        Value = value;
        Reason = reason;
        Rescaled = rescaled;
    }

    public WriteKind Kind { get; }

    /// <summary>
    ///     The typed value to write, or the normalized text for a <see cref="WriteKind.SetValueString" />
    ///     write; <see langword="null" /> on failure.
    /// </summary>
    public object? Value { get; }

    /// <summary>The reason the conversion failed; <see langword="null" /> otherwise.</summary>
    public string? Reason { get; }

    /// <summary>
    ///     Whether the written value was rescaled between a measured parameter and a bare number, so it
    ///     differs from the source's stored value although both parameters are numeric.
    /// </summary>
    public bool Rescaled { get; }

    public static ConversionResult Fail(string reason) => new(WriteKind.Fail, null, reason);
}
