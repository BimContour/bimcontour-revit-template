using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The MCP tool surface answers in the Revit interface language: every known tool carries a
///     Russian and an English text, and an unknown name still receives a localized sentence.
/// </summary>
public sealed class McpToolCatalogTests
{
    private static readonly string[] KnownToolNames =
    [
        McpToolCatalog.BridgeStatusTool,
        McpToolCatalog.ListCommandsTool,
        McpToolCatalog.InvokeCommandTool,
        McpToolCatalog.PreviewCommandTool,
        McpToolCatalog.ListBridgesTool,
        McpToolCatalog.SelectBridgeTool,
        McpToolCatalog.SendCodeTool,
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

    [Test]
    public async Task EveryKnownTool_HasDistinctRussianAndEnglishDescriptions()
    {
        foreach (var toolName in KnownToolNames)
        {
            var russian = McpToolCatalog.Describe(toolName, isRussian: true);
            var english = McpToolCatalog.Describe(toolName, isRussian: false);

            await Assert.That(string.IsNullOrWhiteSpace(russian)).IsFalse();
            await Assert.That(string.IsNullOrWhiteSpace(english)).IsFalse();
            await Assert.That(russian).IsNotEqualTo(english);
            await Assert.That(IsFallback(russian, toolName, isRussian: true)).IsFalse();
            await Assert.That(IsFallback(english, toolName, isRussian: false)).IsFalse();
        }
    }

    [Test]
    public async Task UnknownTool_GetsALocalizedFallback()
    {
        const string unknownToolName = "unknown_tool";

        var russian = McpToolCatalog.Describe(unknownToolName, isRussian: true);
        var english = McpToolCatalog.Describe(unknownToolName, isRussian: false);

        await Assert.That(russian.Contains(unknownToolName, StringComparison.Ordinal)).IsTrue();
        await Assert.That(english.Contains(unknownToolName, StringComparison.Ordinal)).IsTrue();
        await Assert.That(IsFallback(russian, unknownToolName, isRussian: true)).IsTrue();
        await Assert.That(IsFallback(english, unknownToolName, isRussian: false)).IsTrue();
    }

    [Test]
    public async Task ModifyingNote_IsLocalized()
    {
        var russian = McpToolCatalog.ModifyingNote(isRussian: true);
        var english = McpToolCatalog.ModifyingNote(isRussian: false);

        await Assert.That(string.IsNullOrWhiteSpace(russian)).IsFalse();
        await Assert.That(string.IsNullOrWhiteSpace(english)).IsFalse();
        await Assert.That(russian).IsNotEqualTo(english);
    }

    private static bool IsFallback(string text, string toolName, bool isRussian)
        => isRussian
            ? text == $"Команда моста Revit «{toolName}»."
            : text == $"Revit bridge command '{toolName}'.";
}
