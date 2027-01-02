using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace BimContour.Revit.Operations.Core;

/// <summary>Describes one public input property. The JSON name defaults to camelCase.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OperationInputAttribute : Attribute
{
    /// <summary>Overrides the JSON property name.</summary>
    public string? Name { get; set; }

    /// <summary>Hint shown to an MCP client.</summary>
    public string? Description { get; set; }

    /// <summary>Marks a reference-type property as mandatory. Non-nullable value types are mandatory by default.</summary>
    public bool Required { get; set; }
}

/// <summary>Restricts a string input to a fixed set of values, published as a JSON Schema enum.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OperationAllowedValuesAttribute : Attribute
{
    public OperationAllowedValuesAttribute(params string[] values) => Values = values ?? Array.Empty<string>();
    public IReadOnlyList<string> Values { get; }
}

/// <summary>Numeric bounds published as JSON Schema minimum/maximum and checked before execution.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OperationRangeAttribute : Attribute
{
    public OperationRangeAttribute(double minimum, double maximum)
    {
        Minimum = minimum;
        Maximum = maximum;
    }

    public double Minimum { get; }
    public double Maximum { get; }
}

/// <summary>
///     Builds a JSON Schema from a typed input class and binds a JSON object to it. Unknown
///     properties, missing required properties and wrong JSON kinds are rejected before the Revit
///     thread or an approval token is touched.
/// </summary>
public static class OperationSchemaBinder
{
    private static readonly ConcurrentDictionary<Type, InputObjectModel> Models = new();

    /// <summary>Creates the JSON Schema of an input type.</summary>
    /// <param name="inputType">The public input DTO type.</param>
    public static JsonObject CreateSchema(Type inputType)
    {
        if (inputType is null) throw new ArgumentNullException(nameof(inputType));
        var model = GetModel(inputType);
        var schema = CreateShapeSchema(new Shape { Kind = ShapeKind.Object, Type = inputType, Properties = model.Properties });
        if (schema["type"]?.GetValue<string>() != "object")
            throw new InvalidOperationException("An operation input schema must be a JSON object.");
        return schema;
    }

    /// <summary>Binds a JSON object to the input type without calling business validation.</summary>
    public static OperationValidationResult TryBind(
        JsonElement arguments,
        Type inputType,
        out object? input,
        out IReadOnlyList<OperationValidationIssue> issues)
    {
        if (inputType is null) throw new ArgumentNullException(nameof(inputType));
        input = null;
        var model = GetModel(inputType);
        var found = new List<OperationValidationIssue>();
        var shape = new Shape { Kind = ShapeKind.Object, Type = inputType, Properties = model.Properties };
        ValidateObject(arguments, shape, string.Empty, found);
        if (found.Count > 0)
        {
            issues = found.AsReadOnly();
            return OperationValidationResult.Failure(issues);
        }

        try
        {
            input = JsonSerializer.Deserialize(arguments.GetRawText(), inputType, OperationJson.Options);
            if (input is null)
            {
                issues = new[] { new OperationValidationIssue("Input is required.", null) };
                return OperationValidationResult.Failure(issues);
            }
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or ArgumentException)
        {
            var message = exception is JsonException json && !string.IsNullOrWhiteSpace(json.Path)
                ? json.Message + " (at " + json.Path + ")"
                : exception.Message;
            issues = new[] { new OperationValidationIssue(message, null) };
            return OperationValidationResult.Failure(issues);
        }

        issues = Array.Empty<OperationValidationIssue>();
        return OperationValidationResult.Success;
    }

    /// <summary>Serializes a bound input object to a mutable JSON node.</summary>
    public static JsonNode? Serialize(object? input, Type inputType)
        => OperationJson.SerializeToNode(input, inputType);

    private static InputObjectModel GetModel(Type type)
        => Models.GetOrAdd(type, BuildModel);

    private static InputObjectModel BuildModel(Type type)
    {
        if (type.IsAbstract || type.IsInterface || type.IsPrimitive || type == typeof(string))
            throw new ArgumentException("An operation input type must be a concrete object DTO.", nameof(type));

        var properties = new List<InputProperty>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0) continue;
            if (property.GetCustomAttribute<JsonIgnoreAttribute>() is not null) continue;

            var attribute = property.GetCustomAttribute<OperationInputAttribute>();
            var jsonName = attribute?.Name;
            if (string.IsNullOrWhiteSpace(jsonName))
                jsonName = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name;
            if (string.IsNullOrWhiteSpace(jsonName))
                jsonName = ToCamelCase(property.Name);

            var underlying = Nullable.GetUnderlyingType(property.PropertyType);
            var required = attribute?.Required == true
                           || (property.PropertyType.IsValueType && underlying is null);
            var shape = CreateShape(property.PropertyType, new HashSet<Type>());
            shape.Nullable = underlying is not null || !property.PropertyType.IsValueType;
            shape.AllowedValues = property.GetCustomAttribute<OperationAllowedValuesAttribute>()?.Values;
            var range = property.GetCustomAttribute<OperationRangeAttribute>();
            if (range is not null)
            {
                shape.Minimum = range.Minimum;
                shape.Maximum = range.Maximum;
            }

            properties.Add(new InputProperty(
                property,
                jsonName!,
                attribute?.Description ?? string.Empty,
                required,
                shape));
        }

        properties.Sort((left, right) => string.CompareOrdinal(left.JsonName, right.JsonName));
        return new InputObjectModel(type, properties);
    }

    private static Shape CreateShape(Type type, ISet<Type> visiting)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null) type = underlying;

        if (type == typeof(string) || type == typeof(Guid) || type == typeof(DateTime) || type == typeof(DateTimeOffset))
            return new Shape { Kind = ShapeKind.String, Type = type };
        if (type == typeof(bool)) return new Shape { Kind = ShapeKind.Boolean, Type = type };
        if (type.IsEnum)
            return new Shape { Kind = ShapeKind.Enum, Type = type, EnumNames = Enum.GetNames(type) };
        if (IsInteger(type)) return new Shape { Kind = ShapeKind.Integer, Type = type };
        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal))
            return new Shape { Kind = ShapeKind.Number, Type = type };
        if (type.IsArray)
            return new Shape { Kind = ShapeKind.Array, Type = type, Element = CreateShape(type.GetElementType()!, visiting) };

        var enumerable = FindGenericEnumerable(type);
        if (enumerable is not null)
            return new Shape { Kind = ShapeKind.Array, Type = type, Element = CreateShape(enumerable.GetGenericArguments()[0], visiting) };

        if (type.IsClass || (type.IsValueType && !type.IsPrimitive))
        {
            if (!visiting.Add(type))
                return new Shape { Kind = ShapeKind.Any, Type = type };
            try
            {
                var model = GetModel(type);
                return new Shape
                {
                    Kind = ShapeKind.Object,
                    Type = type,
                    Properties = model.Properties
                };
            }
            finally
            {
                visiting.Remove(type);
            }
        }

        return new Shape { Kind = ShapeKind.Any, Type = type };
    }

    private static JsonObject CreateShapeSchema(Shape shape)
    {
        var schema = new JsonObject();
        switch (shape.Kind)
        {
            case ShapeKind.String:
                schema["type"] = "string";
                if (shape.AllowedValues is { Count: > 0 })
                    schema["enum"] = new JsonArray(shape.AllowedValues.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());
                break;
            case ShapeKind.Enum:
                schema["type"] = "string";
                schema["enum"] = new JsonArray((shape.EnumNames ?? Array.Empty<string>())
                    .Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());
                break;
            case ShapeKind.Integer:
                schema["type"] = "integer";
                WriteRange(schema, shape);
                break;
            case ShapeKind.Number:
                schema["type"] = "number";
                WriteRange(schema, shape);
                break;
            case ShapeKind.Boolean:
                schema["type"] = "boolean";
                break;
            case ShapeKind.Array:
                schema["type"] = "array";
                schema["items"] = CreateShapeSchema(shape.Element ?? new Shape { Kind = ShapeKind.Any });
                break;
            case ShapeKind.Object:
                var properties = new JsonObject();
                var required = new JsonArray();
                foreach (var property in shape.Properties ?? Array.Empty<InputProperty>())
                {
                    var propertySchema = CreateShapeSchema(property.Shape);
                    if (!string.IsNullOrWhiteSpace(property.Description)) propertySchema["description"] = property.Description;
                    properties[property.JsonName] = propertySchema;
                    if (property.Required) required.Add(property.JsonName);
                }
                schema["type"] = "object";
                schema["properties"] = properties;
                schema["additionalProperties"] = false;
                if (required.Count > 0) schema["required"] = required;
                break;
        }
        return schema;
    }

    private static void WriteRange(JsonObject schema, Shape shape)
    {
        if (shape.Minimum.HasValue) schema["minimum"] = shape.Minimum.Value;
        if (shape.Maximum.HasValue) schema["maximum"] = shape.Maximum.Value;
    }

    private static void ValidateObject(
        JsonElement value,
        Shape shape,
        string path,
        ICollection<OperationValidationIssue> issues)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new OperationValidationIssue(
                path.Length == 0 ? "The arguments must be a JSON object." : "Expected an object.",
                path.Length == 0 ? null : path));
            return;
        }

        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in shape.Properties ?? Array.Empty<InputProperty>())
        {
            known.Add(property.JsonName);
            var propertyPath = Join(path, property.JsonName);
            if (!value.TryGetProperty(property.JsonName, out var propertyValue))
            {
                if (property.Required)
                    issues.Add(new OperationValidationIssue("Required argument is missing.", propertyPath, "missing_argument"));
                continue;
            }

            ValidateValue(propertyValue, property.Shape, propertyPath, property.Required, issues);
        }

        foreach (var property in value.EnumerateObject())
        {
            if (!known.Contains(property.Name))
                issues.Add(new OperationValidationIssue(
                    "Unknown argument '" + property.Name + "'.",
                    Join(path, property.Name),
                    "unknown_argument"));
        }
    }

    private static void ValidateValue(
        JsonElement value,
        Shape shape,
        string path,
        bool required,
        ICollection<OperationValidationIssue> issues)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (required || !shape.Nullable)
                issues.Add(new OperationValidationIssue("Expected " + Describe(shape) + ", got null.", path));
            return;
        }

        switch (shape.Kind)
        {
            case ShapeKind.String:
                if (value.ValueKind != JsonValueKind.String)
                {
                    issues.Add(WrongKind(shape, value, path));
                    return;
                }
                if (shape.AllowedValues is { Count: > 0 })
                {
                    var text = value.GetString() ?? string.Empty;
                    if (!shape.AllowedValues.Any(allowed => string.Equals(allowed, text, StringComparison.OrdinalIgnoreCase)))
                        issues.Add(new OperationValidationIssue(
                            "Expected one of: " + string.Join(", ", shape.AllowedValues) + ".",
                            path,
                            "invalid_argument"));
                }
                break;

            case ShapeKind.Enum:
                if (value.ValueKind != JsonValueKind.String)
                {
                    issues.Add(WrongKind(shape, value, path));
                    return;
                }
                var name = value.GetString();
                if ((shape.EnumNames ?? Array.Empty<string>()).All(candidate =>
                        !string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)))
                    issues.Add(new OperationValidationIssue(
                        "Expected one of: " + string.Join(", ", shape.EnumNames ?? Array.Empty<string>()) + ".",
                        path));
                break;

            case ShapeKind.Integer:
                if (value.ValueKind != JsonValueKind.Number
                    || (!value.TryGetInt64(out _) && !value.TryGetUInt64(out _) && !IsIntegralDouble(value)))
                {
                    issues.Add(WrongKind(shape, value, path));
                    return;
                }
                ValidateRange(value, shape, path, issues);
                break;

            case ShapeKind.Number:
                if (value.ValueKind != JsonValueKind.Number)
                {
                    issues.Add(WrongKind(shape, value, path));
                    return;
                }
                ValidateRange(value, shape, path, issues);
                break;

            case ShapeKind.Boolean:
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    issues.Add(WrongKind(shape, value, path));
                break;

            case ShapeKind.Array:
                if (value.ValueKind != JsonValueKind.Array)
                {
                    issues.Add(WrongKind(shape, value, path));
                    return;
                }
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    ValidateValue(item, shape.Element ?? new Shape { Kind = ShapeKind.Any }, path + "[" + index + "]", true, issues);
                    index++;
                }
                break;

            case ShapeKind.Object:
                ValidateObject(value, shape, path, issues);
                break;
        }
    }

    private static void ValidateRange(JsonElement value, Shape shape, string path, ICollection<OperationValidationIssue> issues)
    {
        if (!shape.Minimum.HasValue && !shape.Maximum.HasValue) return;
        if (!value.TryGetDouble(out var number)) return;
        if ((shape.Minimum.HasValue && number < shape.Minimum.Value)
            || (shape.Maximum.HasValue && number > shape.Maximum.Value))
            issues.Add(new OperationValidationIssue(
                "Expected a value between " + shape.Minimum?.ToString(CultureInfo.InvariantCulture)
                + " and " + shape.Maximum?.ToString(CultureInfo.InvariantCulture) + ".",
                path));
    }

    private static OperationValidationIssue WrongKind(Shape shape, JsonElement value, string path)
        => new("Expected " + Describe(shape) + ", got " + value.ValueKind.ToString().ToLowerInvariant() + ".", path);

    private static string Describe(Shape shape)
        => shape.Kind switch
        {
            ShapeKind.String => "string",
            ShapeKind.Enum => "string",
            ShapeKind.Integer => "integer",
            ShapeKind.Number => "number",
            ShapeKind.Boolean => "boolean",
            ShapeKind.Array => "array",
            ShapeKind.Object => "object",
            _ => "JSON value"
        };

    private static bool IsIntegralDouble(JsonElement value)
    {
        if (!value.TryGetDouble(out var number) || double.IsInfinity(number) || double.IsNaN(number)) return false;
        return Math.Abs(number - Math.Round(number)) < double.Epsilon;
    }

    private static bool IsInteger(Type type)
        => type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
           || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);

    private static Type? FindGenericEnumerable(Type type)
    {
        if (type == typeof(string)) return null;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)) return type;
        return type.GetInterfaces().FirstOrDefault(candidate =>
            candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>));
    }

    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name) || !char.IsUpper(name[0])) return name;
        if (name.Length == 1) return name.ToLowerInvariant();
        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    private static string Join(string path, string name) => path.Length == 0 ? name : path + "." + name;

    private sealed class InputObjectModel
    {
        public InputObjectModel(Type type, IReadOnlyList<InputProperty> properties)
        {
            Type = type;
            Properties = properties;
        }

        public Type Type { get; }
        public IReadOnlyList<InputProperty> Properties { get; }
    }

    private sealed class InputProperty
    {
        public InputProperty(PropertyInfo property, string jsonName, string description, bool required, Shape shape)
        {
            Property = property;
            JsonName = jsonName;
            Description = description;
            Required = required;
            Shape = shape;
        }

        public PropertyInfo Property { get; }
        public string JsonName { get; }
        public string Description { get; }
        public bool Required { get; }
        public Shape Shape { get; }
    }

    private enum ShapeKind { Any, String, Enum, Integer, Number, Boolean, Array, Object }

    private sealed class Shape
    {
        public ShapeKind Kind { get; set; }
        public Type? Type { get; set; }
        public bool Nullable { get; set; }
        public Shape? Element { get; set; }
        public IReadOnlyList<InputProperty>? Properties { get; set; }
        public IReadOnlyList<string>? AllowedValues { get; set; }
        public IReadOnlyList<string>? EnumNames { get; set; }
        public double? Minimum { get; set; }
        public double? Maximum { get; set; }
    }
}
