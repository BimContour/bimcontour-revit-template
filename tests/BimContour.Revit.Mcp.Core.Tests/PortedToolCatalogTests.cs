using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The command kernel ported from KenLP/RevitMCPServer carries its own MCP tool surface and
///     tool profiles. The catalogue is embedded as a resource; these tests fail when the resource
///     is missing, empty, loses a schema/annotation or no longer covers the profiles of every tool.
/// </summary>
public sealed class PortedToolCatalogTests
{
    [Test]
    public async Task Catalogue_Carries_101_Ported_Tools()
    {
        var tools = PortedToolCatalog.All;

        await Assert.That(tools.Count).IsEqualTo(101);
        await Assert.That(tools.All(tool => tool.Name.StartsWith("revit_", StringComparison.Ordinal))).IsTrue();
        await Assert.That(tools.Any(tool => tool.Name == "revit_set_parameter")).IsTrue();
        await Assert.That(tools.Any(tool => tool.Name == "revit_batch")).IsTrue();
        await Assert.That(tools.Any(tool => tool.Name == "revit_recipe_clash_review")).IsTrue();
        await Assert.That(tools.Any(tool => tool.Name == "revit_recipe_documentation_audit")).IsTrue();

        // The upstream server keeps create_spot_elevation hidden from its MCP surface.
        await Assert.That(tools.Any(tool => tool.Name == "revit_create_spot_elevation")).IsFalse();
    }

    [Test]
    public async Task Every_Ported_Tool_Has_A_Raw_Schema_And_Annotations()
    {
        foreach (var tool in PortedToolCatalog.All)
        {
            await Assert.That(tool.HasRawInputSchema).IsTrue();
            await Assert.That(tool.Arguments.Count).IsEqualTo(0);
            await Assert.That(tool.Annotations).IsNotNull();
            await Assert.That(tool.Annotations!.ReadOnlyHint).IsNotNull();
            await Assert.That(tool.Annotations.OpenWorldHint).IsFalse();
            await Assert.That(string.IsNullOrWhiteSpace(tool.Description.Ru)).IsFalse();
            await Assert.That(string.IsNullOrWhiteSpace(tool.Description.En)).IsFalse();
            await Assert.That(tool.Description.Ru).IsNotEqualTo(tool.Description.En);
            await Assert.That(tool.CreateInputSchema(isRussian: false)["type"]?.Value<string>()).IsEqualTo("object");
        }
    }

    [Test]
    public async Task Kernel_Command_Differs_From_Tool_Name_For_Get_Version()
    {
        await Assert.That(McpToolCatalog.TryGet("revit_get_version", out var definition)).IsTrue();
        await Assert.That(definition!.KernelCommand).IsEqualTo("get_revit_version");
        await Assert.That(McpToolCatalog.TryGet("revit_ping", out var ping)).IsTrue();
        await Assert.That(ping!.KernelCommand).IsEqualTo("ping");
    }

    [Test]
    public async Task Ported_Write_Tool_Declares_DryRun_And_ApprovalToken()
    {
        await Assert.That(McpToolCatalog.TryGet("revit_set_parameter", out var definition)).IsTrue();
        var schema = definition!.CreateInputSchema(isRussian: false);

        await Assert.That(schema["properties"]?["dryRun"]?["type"]?.Value<string>()).IsEqualTo("boolean");
        await Assert.That(schema["properties"]?["approvalToken"]?["type"]?.Value<string>()).IsEqualTo("string");
        await Assert.That(schema["required"]?.Values<string>()).Contains("id");
    }

    [Test]
    public async Task Profiles_Cover_Every_Ported_Tool_And_Always_Keep_Core()
    {
        var allProfiles = PortedToolProfiles.Names.ToList();
        await Assert.That(allProfiles).Contains("core");
        await Assert.That(allProfiles).Contains("editing");
        await Assert.That(allProfiles).Contains("documentation");

        var enabled = PortedToolProfiles.ResolveEnabled("documentation,view")!;
        await Assert.That(enabled.Contains("core")).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_list_elements", enabled)).IsFalse();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_set_parameter", enabled)).IsFalse();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_create_sheet", enabled)).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_batch", enabled)).IsTrue();

        // Platform tools and plugin skills are not part of the upstream profile map.
        await Assert.That(PortedToolProfiles.AllowsTool("delete_element", enabled)).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("skill_cutoff_audit", enabled)).IsTrue();
    }

    [Test]
    public async Task RecipesProfile_Carries_TheDocumentationRecipe()
    {
        var enabled = PortedToolProfiles.ResolveEnabled("recipes")!;

        await Assert.That(PortedToolProfiles.AllowsTool("revit_recipe_documentation_audit", enabled)).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_recipe_model_health_triage", enabled)).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_recipe_clash_review", enabled)).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_set_parameter", enabled)).IsFalse();
    }

    [Test]
    public async Task Unset_Profile_Shows_Everything()
    {
        await Assert.That(PortedToolProfiles.ResolveEnabled(null)).IsNull();
        await Assert.That(PortedToolProfiles.ResolveEnabled("  ")).IsNull();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_create_wall", null)).IsTrue();
    }

    [Test]
    public async Task Unknown_Profile_Is_Ignored_And_Core_Remains()
    {
        var enabled = PortedToolProfiles.ResolveEnabled("does-not-exist")!;
        await Assert.That(enabled.Count).IsEqualTo(1);
        await Assert.That(enabled.Contains("core")).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_ping", enabled)).IsTrue();
        await Assert.That(PortedToolProfiles.AllowsTool("revit_create_wall", enabled)).IsFalse();
    }
}
