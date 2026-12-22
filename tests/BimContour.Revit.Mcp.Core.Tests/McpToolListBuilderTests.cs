using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The <c>tools/list</c> payload is assembled in Core from the bridge catalogue: the built-in
///     tools are always present with their schemas, a modifying command carries the modifying note,
///     a schema-less skill stays permissive and duplicates are advertised once.
/// </summary>
public sealed class McpToolListBuilderTests
{
    private static JObject Command(string name, string description, bool readOnly, JObject? schema = null)
    {
        var command = new JObject
        {
            ["name"] = name,
            ["description"] = description,
            ["readOnly"] = readOnly
        };

        if (schema is not null) command["inputSchema"] = schema;
        return command;
    }

    [Test]
    public async Task BuiltInToolsAreAlwaysPresentWithSchemas()
    {
        var tools = McpToolListBuilder.Build(null, isRussian: true);

        await Assert.That(tools.Count).IsEqualTo(7);

        var names = tools.Select(tool => tool?["name"]?.Value<string>()).ToList();
        await Assert.That(names).Contains(McpToolCatalog.BridgeStatusTool);
        await Assert.That(names).Contains(McpToolCatalog.ListCommandsTool);
        await Assert.That(names).Contains(McpToolCatalog.InvokeCommandTool);
        await Assert.That(names).Contains(McpToolCatalog.PreviewCommandTool);
        await Assert.That(names).Contains(McpToolCatalog.ListBridgesTool);
        await Assert.That(names).Contains(McpToolCatalog.SelectBridgeTool);
        await Assert.That(names).Contains(McpToolCatalog.SendCodeTool);

        foreach (var tool in tools)
            await Assert.That(tool?["inputSchema"]).IsNotNull();
    }

    [Test]
    public async Task ModifyingCommandCarriesTheModifyingNote()
    {
        var commands = new JArray(Command("delete_element", "Delete elements.", readOnly: false));

        var tools = McpToolListBuilder.Build(commands, isRussian: false);
        var tool = tools.Single(item => item?["name"]?.Value<string>() == "delete_element");

        var description = tool?["description"]?.Value<string>() ?? string.Empty;
        await Assert.That(description).Contains("Delete elements.");
        await Assert.That(description).Contains(McpToolCatalog.ModifyingNote(isRussian: false));
        await Assert.That(description.Contains("confirm", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    [Test]
    public async Task ReadOnlyCommandCarriesNoNote()
    {
        var commands = new JArray(Command("get_selected_elements", "Selection.", readOnly: true));

        var tools = McpToolListBuilder.Build(commands, isRussian: false);
        var tool = tools.Single(item => item?["name"]?.Value<string>() == "get_selected_elements");

        var description = tool?["description"]?.Value<string>() ?? string.Empty;
        await Assert.That(description.Contains("Modifying", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    [Test]
    public async Task CommandSchemaIsForwarded()
    {
        var schema = McpToolCatalog.InputSchema("delete_element", isRussian: true);
        var commands = new JArray(Command("delete_element", "Delete.", readOnly: false, schema));

        var tools = McpToolListBuilder.Build(commands, isRussian: true);
        var tool = tools.Single(item => item?["name"]?.Value<string>() == "delete_element");

        await Assert.That(tool?["inputSchema"]?["required"]?[0]?.Value<string>()).IsEqualTo("elementIds");
    }

    [Test]
    public async Task CommandWithoutSchemaFallsBackToPermissiveObject()
    {
        var commands = new JArray(Command("skill_legacy", "Old skill.", readOnly: true));

        var tools = McpToolListBuilder.Build(commands, isRussian: true);
        var tool = tools.Single(item => item?["name"]?.Value<string>() == "skill_legacy");

        await Assert.That(tool?["inputSchema"]?["type"]?.Value<string>()).IsEqualTo("object");
        await Assert.That(tool?["inputSchema"]?["additionalProperties"]?.Value<bool>()).IsTrue();
    }

    [Test]
    public async Task DuplicateAndBuiltInNamesAreSkipped()
    {
        var commands = new JArray(
            Command("delete_element", "First.", readOnly: false),
            Command("delete_element", "Second.", readOnly: false),
            Command(McpToolCatalog.BridgeStatusTool, "Shadowed built-in.", readOnly: true));

        var tools = McpToolListBuilder.Build(commands, isRussian: true);
        var names = tools.Select(tool => tool?["name"]?.Value<string>()).ToList();

        await Assert.That(names.Count(name => name == "delete_element")).IsEqualTo(1);
        await Assert.That(names.Count(name => name == McpToolCatalog.BridgeStatusTool)).IsEqualTo(1);
    }

    [Test]
    public async Task UnknownCommandWithoutDescriptionGetsTheCatalogFallback()
    {
        var commands = new JArray(new JObject
        {
            ["name"] = "phantom_command",
            ["readOnly"] = true
        });

        var tools = McpToolListBuilder.Build(commands, isRussian: true);
        var tool = tools.Single(item => item?["name"]?.Value<string>() == "phantom_command");

        await Assert.That(tool?["description"]?.Value<string>()).Contains("phantom_command");
    }
}
