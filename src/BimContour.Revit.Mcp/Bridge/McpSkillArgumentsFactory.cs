using System.Globalization;
using BimContour.Revit.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     Normalizes the JSON arguments of a skill tool into <see cref="BimContourSkillArguments" />:
///     scalars and arrays of primitives, formatted with the invariant culture. A nested object is
///     passed as its JSON text, so a skill that needs it can read it without its own JSON parser.
/// </summary>
public static class McpSkillArgumentsFactory
{
    /// <summary>Converts the request parameters; <see langword="null" /> yields an empty set.</summary>
    /// <param name="parameters">The <c>params</c> object of the JSON-RPC request.</param>
    public static BimContourSkillArguments Create(JObject? parameters)
    {
        if (parameters is null) return BimContourSkillArguments.Empty;

        var values = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var property in parameters.Properties())
        {
            var items = ToValues(property.Value);
            if (items.Count > 0) values[property.Name] = items;
        }

        return values.Count == 0 ? BimContourSkillArguments.Empty : new BimContourSkillArguments(values);
    }

    private static IReadOnlyList<string> ToValues(JToken? token)
    {
        if (token is null) return Array.Empty<string>();

        if (token is JArray array)
        {
            var items = new List<string>(array.Count);
            foreach (var element in array)
            {
                var text = ToValueText(element);
                if (text is not null) items.Add(text);
            }

            return items;
        }

        var value = ToValueText(token);
        return value is null ? Array.Empty<string>() : new[] { value };
    }

    private static string? ToValueText(JToken? token)
        => token switch
        {
            null => null,
            JValue value when value.Type == JTokenType.Null => null,
            JValue value when value.Type == JTokenType.Integer => value.Value<long>().ToString(CultureInfo.InvariantCulture),
            JValue value when value.Type == JTokenType.Float => value.Value<double>().ToString("R", CultureInfo.InvariantCulture),
            JValue value when value.Type == JTokenType.Boolean => value.Value<bool>() ? bool.TrueString : bool.FalseString,
            JValue value => value.Value<string>() ?? string.Empty,
            JObject nested => nested.ToString(Formatting.None),
            _ => null
        };
}
