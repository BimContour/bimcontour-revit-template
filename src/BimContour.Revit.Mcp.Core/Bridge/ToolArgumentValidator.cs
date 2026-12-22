using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>Why a request does not match the tool's argument schema.</summary>
public enum ToolArgumentErrorKind
{
    /// <summary>The request carries a property the tool does not declare.</summary>
    UnknownArgument,

    /// <summary>A required argument is absent (or explicitly null).</summary>
    MissingArgument,

    /// <summary>The argument value has another JSON type than the schema declares.</summary>
    WrongType
}

/// <summary>One mismatch between a request and the declared tool arguments.</summary>
public sealed class ToolArgumentError
{
    /// <summary>Creates the mismatch.</summary>
    /// <param name="kind">What is wrong.</param>
    /// <param name="argumentName">The argument the mismatch concerns.</param>
    /// <param name="expected">The declared type, for <see cref="ToolArgumentErrorKind.WrongType" />.</param>
    /// <param name="actual">The JSON type the request carried, for the error message.</param>
    public ToolArgumentError(
        ToolArgumentErrorKind kind,
        string argumentName,
        ToolArgumentType expected = ToolArgumentType.Json,
        string? actual = null)
    {
        Kind = kind;
        ArgumentName = argumentName ?? throw new ArgumentNullException(nameof(argumentName));
        Expected = expected;
        Actual = actual;
    }

    /// <summary>What is wrong.</summary>
    public ToolArgumentErrorKind Kind { get; }

    /// <summary>The argument the mismatch concerns.</summary>
    public string ArgumentName { get; }

    /// <summary>The declared type.</summary>
    public ToolArgumentType Expected { get; }

    /// <summary>The JSON type the request carried.</summary>
    public string? Actual { get; }
}

/// <summary>
///     Validates a request against the arguments its tool declares. The bridge runs this before the
///     Revit thread sees the call, so a typo or a missing wrapper property becomes a precise error
///     («unknown argument 'elementids', expected: elementIds») instead of a ported command failing
///     deep inside with a Chinese or English trace.
/// </summary>
public static class ToolArgumentValidator
{
    /// <summary>Checks the request parameters against the tool definition.</summary>
    /// <param name="parameters">The <c>params</c> object of the request; may be null.</param>
    /// <param name="definition">The tool whose arguments are declared.</param>
    public static IReadOnlyList<ToolArgumentError> Validate(JObject? parameters, McpToolDefinition definition)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));

        // Free-form payloads (ported domain models) and complete raw schemas of the command kernel
        // ported from KenLP/RevitMCPServer are validated by the command itself.
        if (parameters is null || definition.AllowUnknownArguments || definition.HasRawInputSchema)
            return Array.Empty<ToolArgumentError>();

        var declared = new Dictionary<string, ToolArgument>(StringComparer.Ordinal);
        foreach (var argument in definition.Arguments) declared[argument.Name] = argument;

        var errors = new List<ToolArgumentError>();

        foreach (var property in parameters.Properties())
        {
            if (!declared.TryGetValue(property.Name, out var argument))
            {
                errors.Add(new ToolArgumentError(ToolArgumentErrorKind.UnknownArgument, property.Name));
                continue;
            }

            var value = property.Value;
            if (value is null || value.Type == JTokenType.Null) continue;

            if (!Matches(argument, value))
                errors.Add(new ToolArgumentError(
                    ToolArgumentErrorKind.WrongType,
                    argument.Name,
                    argument.Type,
                    DescribeType(value.Type)));
        }

        foreach (var argument in definition.Arguments)
        {
            if (!argument.Required) continue;

            var value = parameters[argument.Name];
            if (value is null || value.Type == JTokenType.Null)
                errors.Add(new ToolArgumentError(ToolArgumentErrorKind.MissingArgument, argument.Name));
        }

        return errors;
    }

    private static bool Matches(ToolArgument argument, JToken value)
    {
        if (argument.Type == ToolArgumentType.Json) return true;
        if (!MatchesType(argument.Type, value)) return false;

        if (argument.Type != ToolArgumentType.Array || argument.ItemType == ToolArgumentType.Json) return true;

        foreach (var item in (JArray)value)
        {
            if (item.Type == JTokenType.Null) continue;
            if (!MatchesType(argument.ItemType, item)) return false;
        }

        return true;
    }

    private static bool MatchesType(ToolArgumentType expected, JToken value)
        => expected switch
        {
            ToolArgumentType.String => value.Type == JTokenType.String,
            ToolArgumentType.Integer => IsInteger(value),
            ToolArgumentType.Number => value.Type is JTokenType.Integer or JTokenType.Float,
            ToolArgumentType.Boolean => value.Type == JTokenType.Boolean,
            ToolArgumentType.Object => value.Type == JTokenType.Object,
            ToolArgumentType.Array => value.Type == JTokenType.Array,
            _ => true
        };

    private static bool IsInteger(JToken value)
    {
        if (value.Type == JTokenType.Integer) return true;

        // Agents often send 12.0 for an id; accept it only when it carries no fractional part.
        if (value.Type != JTokenType.Float) return false;

        var number = value.Value<double>();
        return Math.Abs(number - Math.Round(number)) < double.Epsilon;
    }

    private static string DescribeType(JTokenType type)
        => type switch
        {
            JTokenType.Integer => "integer",
            JTokenType.Float => "number",
            JTokenType.String => "string",
            JTokenType.Boolean => "boolean",
            JTokenType.Object => "object",
            JTokenType.Array => "array",
            JTokenType.Null => "null",
            _ => type.ToString().ToLowerInvariant()
        };
}
