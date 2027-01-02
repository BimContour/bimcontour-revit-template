using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace BimContour.Revit.Operations.Core;

/// <summary>JSON conventions shared by typed input binding, schemas and approval/audit fingerprints.</summary>
public static class OperationJson
{
    /// <summary>The serializer options used for operation inputs and typed results.</summary>
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            NumberHandling = JsonNumberHandling.Strict
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    /// <summary>
    ///     Canonical JSON: object properties sorted by ordinal name, no insignificant whitespace,
    ///     array order preserved. Two semantically identical requests have one fingerprint regardless
    ///     of the property order sent by a client.
    /// </summary>
    public static string Canonicalize(JsonElement element)
    {
        var builder = new StringBuilder();
        Write(element, builder);
        return builder.ToString();
    }

    /// <summary>Canonical form of a mutable JSON node.</summary>
    public static string Canonicalize(JsonNode? node)
    {
        if (node is null) return "null";
        using var document = JsonDocument.Parse(node.ToJsonString());
        return Canonicalize(document.RootElement);
    }

    /// <summary>Serializes a typed value to a mutable JSON node using the shared options.</summary>
    public static JsonNode? SerializeToNode(object? value, Type declaredType)
        => value is null ? null : JsonSerializer.SerializeToNode(value, declaredType, Options);

    /// <summary>SHA-256 in the same textual form as the MCP audit log uses.</summary>
    public static string Sha256(string text)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? string.Empty));
        var builder = new StringBuilder("sha256:", 7 + 64);
        foreach (var value in bytes) builder.Append(value.ToString("x2"));
        return builder.ToString();
    }

    private static void Write(JsonElement element, StringBuilder builder)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                builder.Append('{');
                var first = true;
                foreach (var property in SortedProperties(element))
                {
                    if (!first) builder.Append(',');
                    first = false;
                    builder.Append(JsonSerializer.Serialize(property.Name)).Append(':');
                    Write(property.Value, builder);
                }
                builder.Append('}');
                break;

            case JsonValueKind.Array:
                builder.Append('[');
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    if (index++ > 0) builder.Append(',');
                    Write(item, builder);
                }
                builder.Append(']');
                break;

            case JsonValueKind.String:
                builder.Append(JsonSerializer.Serialize(element.GetString()));
                break;

            case JsonValueKind.Number:
                builder.Append(element.GetRawText().Trim());
                break;

            case JsonValueKind.True:
                builder.Append("true");
                break;

            case JsonValueKind.False:
                builder.Append("false");
                break;

            default:
                builder.Append("null");
                break;
        }
    }

    private static System.Collections.Generic.List<JsonProperty> SortedProperties(JsonElement element)
    {
        var properties = new System.Collections.Generic.List<JsonProperty>();
        foreach (var property in element.EnumerateObject()) properties.Add(property);
        properties.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));
        return properties;
    }
}
