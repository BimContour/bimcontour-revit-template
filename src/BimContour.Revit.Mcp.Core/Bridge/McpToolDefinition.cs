using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>The JSON type of a tool argument.</summary>
public enum ToolArgumentType
{
    /// <summary>A JSON string.</summary>
    String,

    /// <summary>A JSON integer (a float with no fractional part is accepted too).</summary>
    Integer,

    /// <summary>A JSON number.</summary>
    Number,

    /// <summary>A JSON boolean.</summary>
    Boolean,

    /// <summary>A JSON object.</summary>
    Object,

    /// <summary>A JSON array; see <see cref="ToolArgument.ItemType" />.</summary>
    Array,

    /// <summary>Any JSON value; the schema puts no type restriction.</summary>
    Json
}

/// <summary>
///     One named argument of a tool: its JSON type, whether the tool requires it, and the short
///     description an AI client reads in the input schema.
/// </summary>
public sealed class ToolArgument
{
    /// <summary>Creates an argument description.</summary>
    /// <param name="name">The JSON property name, exactly as the Revit command reads it.</param>
    /// <param name="type">The JSON type the command expects.</param>
    /// <param name="description">The hint shown to the AI client, in both interface languages.</param>
    /// <param name="required">Whether the command refuses to run without the argument.</param>
    /// <param name="itemType">The element type of an array argument.</param>
    /// <param name="allowFreeForm">
    ///     For object arguments whose fields are a ported domain model: the client may pass any fields,
    ///     the schema only guarantees the argument is an object.
    /// </param>
    public ToolArgument(
        string name,
        ToolArgumentType type,
        ToolText description,
        bool required = false,
        ToolArgumentType itemType = ToolArgumentType.Json,
        bool allowFreeForm = false)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Type = type;
        Description = description;
        Required = required;
        ItemType = itemType;
        AllowFreeForm = allowFreeForm;
    }

    /// <summary>The JSON property name.</summary>
    public string Name { get; }

    /// <summary>The JSON type the command expects.</summary>
    public ToolArgumentType Type { get; }

    /// <summary>The element type of an array argument.</summary>
    public ToolArgumentType ItemType { get; }

    /// <summary>Whether the command refuses to run without the argument.</summary>
    public bool Required { get; }

    /// <summary>The hint shown to the AI client.</summary>
    public ToolText Description { get; }

    /// <summary>Whether an object argument accepts fields the schema does not name.</summary>
    public bool AllowFreeForm { get; }

    /// <summary>Writes the JSON Schema of this argument into the tool's property map.</summary>
    /// <param name="properties">The <c>properties</c> object of the tool schema.</param>
    /// <param name="required">The <c>required</c> array of the tool schema.</param>
    /// <param name="isRussian">Whether the description is resolved for a Russian session.</param>
    public void WriteSchema(JObject properties, JArray required, bool isRussian)
    {
        if (properties is null) throw new ArgumentNullException(nameof(properties));
        if (required is null) throw new ArgumentNullException(nameof(required));

        properties[Name] = CreateSchema(isRussian);
        if (Required) required.Add(Name);
    }

    /// <summary>The JSON Schema of one value of this argument.</summary>
    /// <param name="isRussian">Whether the description is resolved for a Russian session.</param>
    public JObject CreateSchema(bool isRussian)
    {
        var schema = new JObject
        {
            ["description"] = Description.Resolve(isRussian)
        };

        switch (Type)
        {
            case ToolArgumentType.String:
                schema["type"] = "string";
                break;
            case ToolArgumentType.Integer:
                schema["type"] = "integer";
                break;
            case ToolArgumentType.Number:
                schema["type"] = "number";
                break;
            case ToolArgumentType.Boolean:
                schema["type"] = "boolean";
                break;
            case ToolArgumentType.Object:
                schema["type"] = "object";
                schema["additionalProperties"] = AllowFreeForm;
                break;
            case ToolArgumentType.Array:
                schema["type"] = "array";
                schema["items"] = CreateItemSchema();
                break;
            case ToolArgumentType.Json:
                break;
        }

        return schema;
    }

    private JObject CreateItemSchema()
        => ItemType switch
        {
            ToolArgumentType.String => new JObject { ["type"] = "string" },
            ToolArgumentType.Integer => new JObject { ["type"] = "integer" },
            ToolArgumentType.Number => new JObject { ["type"] = "number" },
            ToolArgumentType.Boolean => new JObject { ["type"] = "boolean" },
            ToolArgumentType.Object => new JObject { ["type"] = "object", ["additionalProperties"] = true },
            _ => new JObject()
        };
}

/// <summary>
///     Text shown to an AI client in the two supported Revit interface languages: a Russian session
///     must not answer the agent with tool texts in a language the user did not choose.
/// </summary>
public readonly struct ToolText
{
    /// <summary>Creates the pair.</summary>
    /// <param name="ru">The Russian variant.</param>
    /// <param name="en">The English variant.</param>
    public ToolText(string ru, string en)
    {
        Ru = ru ?? throw new ArgumentNullException(nameof(ru));
        En = en ?? throw new ArgumentNullException(nameof(en));
    }

    /// <summary>The Russian variant.</summary>
    public string Ru { get; }

    /// <summary>The English variant.</summary>
    public string En { get; }

    /// <summary>The variant for the session language.</summary>
    /// <param name="isRussian">Whether Revit runs with the Russian interface.</param>
    public string Resolve(bool isRussian) => isRussian ? Ru : En;
}

/// <summary>
///     MCP tool annotations: a title and the hints a client uses to decide whether a call needs
///     confirmation. They describe the effect on the user's model and files, not on Revit's UI.
/// </summary>
public sealed class McpToolAnnotations
{
    /// <summary>Creates the annotations.</summary>
    /// <param name="title">Short human title of the tool.</param>
    /// <param name="readOnlyHint">The tool leaves the model and files as they were.</param>
    /// <param name="destructiveHint">The tool can change or remove what already exists.</param>
    /// <param name="idempotentHint">Repeating the same call has no further effect.</param>
    /// <param name="openWorldHint">The tool talks to systems beyond the local Revit add-in.</param>
    public McpToolAnnotations(
        string? title,
        bool? readOnlyHint,
        bool? destructiveHint,
        bool? idempotentHint,
        bool? openWorldHint)
    {
        Title = title;
        ReadOnlyHint = readOnlyHint;
        DestructiveHint = destructiveHint;
        IdempotentHint = idempotentHint;
        OpenWorldHint = openWorldHint;
    }

    /// <summary>Short human title of the tool.</summary>
    public string? Title { get; }

    /// <summary>The tool leaves the model and files as they were.</summary>
    public bool? ReadOnlyHint { get; }

    /// <summary>The tool can change or remove what already exists.</summary>
    public bool? DestructiveHint { get; }

    /// <summary>Repeating the same call has no further effect.</summary>
    public bool? IdempotentHint { get; }

    /// <summary>The tool talks to systems beyond the local Revit add-in.</summary>
    public bool? OpenWorldHint { get; }

    /// <summary>The MCP <c>annotations</c> object for <c>tools/list</c>.</summary>
    public JObject ToJson()
    {
        var json = new JObject();
        if (Title is not null) json["title"] = Title;
        if (ReadOnlyHint is not null) json["readOnlyHint"] = ReadOnlyHint.Value;
        if (DestructiveHint is not null) json["destructiveHint"] = DestructiveHint.Value;
        if (IdempotentHint is not null) json["idempotentHint"] = IdempotentHint.Value;
        if (OpenWorldHint is not null) json["openWorldHint"] = OpenWorldHint.Value;
        return json;
    }

    /// <summary>Reads annotations from the ported tool catalogue resource; a missing object yields none.</summary>
    /// <param name="json">The <c>annotations</c> object of a tool entry, or <see langword="null" />.</param>
    public static McpToolAnnotations? FromJson(JObject? json)
    {
        if (json is null) return null;

        return new McpToolAnnotations(
            json["title"]?.Type == JTokenType.String ? json["title"]!.Value<string>() : null,
            json["readOnlyHint"]?.Type == JTokenType.Boolean ? json["readOnlyHint"]!.Value<bool>() : null,
            json["destructiveHint"]?.Type == JTokenType.Boolean ? json["destructiveHint"]!.Value<bool>() : null,
            json["idempotentHint"]?.Type == JTokenType.Boolean ? json["idempotentHint"]!.Value<bool>() : null,
            json["openWorldHint"]?.Type == JTokenType.Boolean ? json["openWorldHint"]!.Value<bool>() : null);
    }
}

/// <summary>
///     The metadata of one MCP tool: its name, whether it changes the model, the description an AI
///     client reads, and the argument schema the bridge validates requests against.
/// </summary>
public sealed class McpToolDefinition
{
    private readonly ToolArgument[] _arguments;
    private readonly JObject? _rawInputSchema;

    /// <summary>Creates the definition.</summary>
    /// <param name="name">The tool name, i.e. the JSON-RPC method.</param>
    /// <param name="readOnly">Whether the tool only reads the model.</param>
    /// <param name="description">The tool text in both interface languages.</param>
    /// <param name="arguments">The declared arguments; empty for a tool with a free-form payload.</param>
    /// <param name="allowUnknownArguments">
    ///     Whether the tool accepts a payload the schema does not name (ported domain models parsed
    ///     from the whole request object, such as the grid or beam-system creation data).
    /// </param>
    public McpToolDefinition(
        string name,
        bool readOnly,
        ToolText description,
        ToolArgument[]? arguments = null,
        bool allowUnknownArguments = false)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        ReadOnly = readOnly;
        Description = description;
        _arguments = arguments ?? Array.Empty<ToolArgument>();
        AllowUnknownArguments = allowUnknownArguments;
    }

    /// <summary>Creates a tool from a ported raw JSON Schema, bypassing the argument-list builder.</summary>
    /// <param name="name">The tool name, i.e. the JSON-RPC method.</param>
    /// <param name="readOnly">Whether the tool only reads the model.</param>
    /// <param name="description">The tool text in both interface languages.</param>
    /// <param name="rawInputSchema">The complete JSON Schema of the tool arguments.</param>
    /// <param name="annotations">MCP annotations, or <see langword="null" />.</param>
    /// <param name="kernelCommand">The command name in the ported kernel when it differs from the tool name.</param>
    /// <param name="hidden">The tool is callable by name but not advertised in <c>tools/list</c>.</param>
    public McpToolDefinition(
        string name,
        bool readOnly,
        ToolText description,
        JObject rawInputSchema,
        McpToolAnnotations? annotations = null,
        string? kernelCommand = null,
        bool hidden = false)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        ReadOnly = readOnly;
        Description = description;
        _arguments = Array.Empty<ToolArgument>();
        _rawInputSchema = rawInputSchema ?? throw new ArgumentNullException(nameof(rawInputSchema));
        Annotations = annotations;
        KernelCommand = kernelCommand;
        Hidden = hidden;
    }

    /// <summary>The tool name, i.e. the JSON-RPC method.</summary>
    public string Name { get; }

    /// <summary>Whether the tool only reads the model.</summary>
    public bool ReadOnly { get; }

    /// <summary>The tool text in both interface languages.</summary>
    public ToolText Description { get; }

    /// <summary>The declared arguments.</summary>
    public IReadOnlyList<ToolArgument> Arguments => _arguments;

    /// <summary>Whether the tool accepts a payload the schema does not name.</summary>
    public bool AllowUnknownArguments { get; }

    /// <summary>MCP annotations of a ported tool (title plus read-only/destructive hints).</summary>
    public McpToolAnnotations? Annotations { get; }

    /// <summary>
    ///     The command name in the ported kernel when it differs from the MCP tool name
    ///     (<c>revit_get_version</c> calls <c>get_revit_version</c>); <see langword="null" /> otherwise.
    /// </summary>
    public string? KernelCommand { get; }

    /// <summary>Whether the tool is callable by name but not advertised in the tool list.</summary>
    public bool Hidden { get; }

    /// <summary>Whether the schema is a complete raw JSON Schema rather than generated from arguments.</summary>
    public bool HasRawInputSchema => _rawInputSchema is not null;

    /// <summary>Whether the tool is implemented by the bridge itself rather than by a command.</summary>
    public bool IsBuiltIn => McpToolCatalog.IsBuiltIn(Name);

    /// <summary>Writes the JSON Schema of the tool arguments.</summary>
    /// <param name="isRussian">Whether the descriptions are resolved for a Russian session.</param>
    public JObject CreateInputSchema(bool isRussian)
    {
        if (_rawInputSchema is not null) return (JObject)_rawInputSchema.DeepClone();

        var properties = new JObject();
        var required = new JArray();

        foreach (var argument in _arguments) argument.WriteSchema(properties, required, isRussian);

        var schema = new JObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["additionalProperties"] = AllowUnknownArguments
        };

        if (required.Count > 0) schema["required"] = required;

        return schema;
    }
}
