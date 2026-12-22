using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The tool catalogue is the single source of the tool surface: every tool and every argument has
///     a description in both interface languages, and the catalogue covers exactly the commands the
///     module factory creates. A new tool that forgets its metadata fails these tests instead of
///     shipping a tools/list entry an AI client cannot call correctly.
/// </summary>
public sealed class McpToolCatalogDefinitionTests
{
    /// <summary>The bridge's own commands: the ported kernel adds its 101 tools on top.</summary>
    private static readonly string[] OwnCommandNames =
    [
        "get_current_view_info",
        "list_documents",
        "activate_document",
        "get_current_view_elements",
        "get_selected_elements",
        "get_available_family_types",
        "ai_element_filter",
        "analyze_model_statistics",
        "get_material_quantities",
        "export_room_data",
        "say_hello",
        "create_point_based_element",
        "create_line_based_element",
        "create_surface_based_element",
        "create_grid",
        "create_level",
        "create_room",
        "create_dimensions",
        "create_structural_framing_system",
        "delete_element",
        "operate_element",
        "color_splash",
        "tag_walls",
        "tag_rooms"
    ];

    /// <summary>The commands the Revit module factory creates, i.e. every non-built-in tool.</summary>
    private static readonly string[] CommandNames =
        OwnCommandNames.Concat(PortedToolCatalog.All.Select(tool => tool.Name)).ToArray();

    [Test]
    public async Task EveryToolHasBothDescriptions()
    {
        foreach (var definition in McpToolCatalog.All)
        {
            await Assert.That(string.IsNullOrWhiteSpace(definition.Description.Ru)).IsFalse();
            await Assert.That(string.IsNullOrWhiteSpace(definition.Description.En)).IsFalse();
            await Assert.That(definition.Description.Ru).IsNotEqualTo(definition.Description.En);
        }
    }

    [Test]
    public async Task EveryArgumentHasBothDescriptions()
    {
        foreach (var definition in McpToolCatalog.All)
        {
            foreach (var argument in definition.Arguments)
            {
                await Assert.That(string.IsNullOrWhiteSpace(argument.Description.Ru)).IsFalse();
                await Assert.That(string.IsNullOrWhiteSpace(argument.Description.En)).IsFalse();
            }
        }
    }

    [Test]
    public async Task CatalogCoversExactlyTheFactoryCommands()
    {
        // Must not throw: the factory and the catalogue describe the same surface.
        McpToolCatalog.EnsureComplete(CommandNames);
    }

    [Test]
    public async Task CatalogRejectsACommandWithoutMetadata()
    {
        var names = CommandNames.Append("phantom_command").ToList();

        InvalidOperationException? exception = null;
        try
        {
            McpToolCatalog.EnsureComplete(names);
        }
        catch (InvalidOperationException caught)
        {
            exception = caught;
        }

        await Assert.That(exception).IsNotNull();
        await Assert.That(exception!.Message.Contains("phantom_command", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task CatalogRejectsACataloguedCommandWithoutImplementation()
    {
        var names = CommandNames.Where(name => name != "delete_element").ToList();

        InvalidOperationException? exception = null;
        try
        {
            McpToolCatalog.EnsureComplete(names);
        }
        catch (InvalidOperationException caught)
        {
            exception = caught;
        }

        await Assert.That(exception).IsNotNull();
        await Assert.That(exception!.Message.Contains("delete_element", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task DeleteElementSchemaRequiresAnIntegerIdArray()
    {
        var schema = McpToolCatalog.InputSchema("delete_element", isRussian: true);
        var elementIds = schema["properties"]?["elementIds"] as JObject;

        await Assert.That(elementIds?["type"]?.Value<string>()).IsEqualTo("array");
        await Assert.That(elementIds?["items"]?["type"]?.Value<string>()).IsEqualTo("integer");

        var required = schema["required"]?.ToObject<string[]>() ?? Array.Empty<string>();
        await Assert.That(required).IsEquivalentTo(new[] { "elementIds" });
        await Assert.That(schema["additionalProperties"]?.Value<bool>()).IsFalse();
    }

    [Test]
    public async Task ViewElementsSchemaDeclaresTheCommandArguments()
    {
        var definition = McpToolCatalog.All.Single(tool => tool.Name == "get_current_view_elements");
        var names = definition.Arguments.Select(argument => argument.Name).ToList();

        await Assert.That(names).Contains("modelCategoryList");
        await Assert.That(names).Contains("includeHidden");
        await Assert.That(names).Contains("limit");
        await Assert.That(names).Contains("parameterNames");
        await Assert.That(definition.AllowUnknownArguments).IsFalse();
    }

    [Test]
    public async Task FreeFormToolsAllowAnUndeclaredPayload()
    {
        foreach (var name in new[] { "create_grid", "create_structural_framing_system" })
        {
            var definition = McpToolCatalog.All.Single(tool => tool.Name == name);
            await Assert.That(definition.AllowUnknownArguments).IsTrue();

            var schema = definition.CreateInputSchema(isRussian: true);
            await Assert.That(schema["additionalProperties"]?.Value<bool>()).IsTrue();
        }
    }

    [Test]
    public async Task ModifyingToolsAreNotMarkedReadOnly()
    {
        var modifying = McpToolCatalog.All.Where(tool => !tool.ReadOnly).Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var name in new[]
                 {
                     "create_point_based_element", "create_line_based_element", "create_surface_based_element",
                     "create_grid", "create_level", "create_room", "create_dimensions",
                     "create_structural_framing_system", "delete_element", "operate_element",
                     "color_splash", "tag_walls", "tag_rooms"
                 })
        {
            await Assert.That(modifying.Contains(name)).IsTrue();
        }

        foreach (var name in new[]
                 {
                     "get_current_view_info", "get_current_view_elements", "get_selected_elements",
                     "get_available_family_types", "ai_element_filter", "analyze_model_statistics",
                     "get_material_quantities", "export_room_data"
                 })
        {
            await Assert.That(modifying.Contains(name)).IsFalse();
        }
    }

    [Test]
    public async Task DryRunToolsAreCatalogued()
    {
        await Assert.That(McpToolCatalog.TryGet(McpToolCatalog.PreviewCommandTool, out var preview)).IsTrue();
        await Assert.That(preview).IsNotNull();
        await Assert.That(preview!.ReadOnly).IsTrue();
        await Assert.That(preview.Arguments.Any(argument => argument.Name == "commandName" && argument.Required)).IsTrue();

        var invoke = McpToolCatalog.InputSchema(McpToolCatalog.InvokeCommandTool, isRussian: false);
        await Assert.That(invoke["properties"]?["dryRun"]?["type"]?.Value<string>()).IsEqualTo("boolean");
    }

    [Test]
    public async Task UnknownToolGetsAPermissiveSchema()
    {
        var schema = McpToolCatalog.InputSchema("skill_unknown", isRussian: true);

        await Assert.That(schema["type"]?.Value<string>()).IsEqualTo("object");
        await Assert.That(schema["additionalProperties"]?.Value<bool>()).IsTrue();
    }
}
