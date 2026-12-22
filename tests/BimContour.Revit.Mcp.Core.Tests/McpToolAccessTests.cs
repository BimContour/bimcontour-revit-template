using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The audit baseline is read-only and a switched-off catalogued tool is refused even when called
///     by its bare kernel name through <c>invoke_command</c>.
/// </summary>
public sealed class McpToolAccessTests
{
    [Test]
    public async Task AuditNamesAreAllReadOnlyCataloguedTools()
    {
        foreach (var name in McpToolAccess.AuditEnabledNames)
        {
            await Assert.That(McpToolCatalog.TryGet(name, out var definition)).IsTrue();
            await Assert.That(definition!.ReadOnly).IsTrue();
            await Assert.That(McpToolCatalog.IsBuiltIn(name)).IsFalse();
        }

        await Assert.That(McpToolAccess.AuditEnabledNames).Contains("revit_get_model_health");
        await Assert.That(McpToolAccess.AuditEnabledNames).Contains("revit_recipe_documentation_audit");
        await Assert.That(McpToolAccess.AuditEnabledNames.Contains("revit_set_parameter")).IsFalse();
    }

    [Test]
    public async Task KernelAliasesResolveToThePortedTool()
    {
        await Assert.That(McpToolAccess.ResolveToolName("set_parameter")).IsNull();
        await Assert.That(McpToolAccess.ResolveKernelToolName("set_parameter")).IsEqualTo("revit_set_parameter");
        await Assert.That(McpToolAccess.ResolveKernelToolName("get_revit_version")).IsEqualTo("revit_get_version");
        await Assert.That(McpToolAccess.ResolveKernelToolName("recipe_documentation_audit"))
            .IsEqualTo("revit_recipe_documentation_audit");
        await Assert.That(McpToolAccess.ResolveKernelToolName("revit_set_parameter")).IsEqualTo("revit_set_parameter");
        await Assert.That(McpToolAccess.ResolveKernelToolName("unknown_command")).IsNull();
    }

    [Test]
    public async Task CollidingBareNamesResolveByExactToolOrKernelContext()
    {
        await Assert.That(McpToolAccess.ResolveToolName("create_level")).IsEqualTo("create_level");
        await Assert.That(McpToolAccess.ResolveKernelToolName("create_level")).IsEqualTo("revit_create_level");
        await Assert.That(McpToolAccess.ResolveToolName("get_selected_elements"))
            .IsEqualTo("get_selected_elements");
        await Assert.That(McpToolAccess.ResolveKernelToolName("get_selected_elements"))
            .IsEqualTo("revit_get_selected_elements");

        var bridgeOnly = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["create_level"] = true,
            ["revit_create_level"] = false
        };
        await Assert.That(McpToolAccess.IsEnabled("create_level", bridgeOnly)).IsTrue();
        await Assert.That(McpToolAccess.IsKernelCommandEnabled("create_level", bridgeOnly)).IsFalse();

        var kernelOnly = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["create_level"] = false,
            ["revit_create_level"] = true
        };
        await Assert.That(McpToolAccess.IsEnabled("create_level", kernelOnly)).IsFalse();
        await Assert.That(McpToolAccess.IsKernelCommandEnabled("create_level", kernelOnly)).IsTrue();
    }

    [Test]
    public async Task DisabledKnownToolIsRefusedButBuiltInsAndUnknownNamesStayAvailable()
    {
        var permissions = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["revit_get_model_health"] = true
        };

        await Assert.That(McpToolAccess.IsEnabled("revit_get_model_health", permissions)).IsTrue();
        await Assert.That(McpToolAccess.IsKernelCommandEnabled("set_parameter", permissions)).IsFalse();
        await Assert.That(McpToolAccess.IsEnabled("revit_set_parameter", permissions)).IsFalse();
        await Assert.That(McpToolAccess.IsEnabled("bridge_status", permissions)).IsTrue();
        await Assert.That(McpToolAccess.IsEnabled("skill_cutoff_audit", permissions)).IsTrue();
    }

    [Test]
    public async Task ExplicitTrueSwitchAllowsAnExactTool()
    {
        var permissions = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["revit_set_parameter"] = true
        };

        await Assert.That(McpToolAccess.IsKernelCommandEnabled("set_parameter", permissions)).IsTrue();
        await Assert.That(McpToolAccess.IsEnabled("revit_set_parameter", permissions)).IsTrue();
        await Assert.That(McpToolAccess.IsEnabled("revit_create_wall", permissions)).IsFalse();
    }
}
