using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     The role profiles: power is the default and enables every command plus <c>send_code</c>; the
///     other presets narrow the surface but still let the user change individual switches.
/// </summary>
public sealed class McpToolProfilesTests
{
    [Test]
    public async Task ProfilesAreOrderedFromAuditToPowerWithCustomLast()
    {
        var expected = new[]
        {
            McpToolProfiles.Audit,
            McpToolProfiles.Coordination,
            McpToolProfiles.Documentation,
            McpToolProfiles.Editing,
            McpToolProfiles.Power,
            McpToolProfiles.Custom
        };

        await Assert.That(McpToolProfiles.All.Select(profile => profile.Id).SequenceEqual(expected)).IsTrue();
        await Assert.That(McpToolProfiles.All[^1].Id).IsEqualTo(McpToolProfiles.Custom);
    }

    [Test]
    public async Task PowerEnablesEveryCommand()
    {
        await Assert.That(McpToolProfiles.TryGet(McpToolProfiles.Power, out var power)).IsTrue();
        await Assert.That(power!.AllowModifyingCommands).IsTrue();
        await Assert.That(power.AllowCodeExecution).IsTrue();

        var allCommands = McpToolCatalog.All
            .Where(definition => !McpToolCatalog.IsBuiltIn(definition.Name))
            .Select(definition => definition.Name)
            .Concat(PortedToolCatalog.All.Select(definition => definition.Name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        await Assert.That(power.ToolNames.Count).IsEqualTo(allCommands.Count);
        await Assert.That(allCommands.All(name => power.ToolNames.Contains(name))).IsTrue();
        await Assert.That(power.ToolNames.Contains("revit_set_parameter")).IsTrue();
        await Assert.That(power.ToolNames.Contains("create_point_based_element")).IsTrue();
        await Assert.That(power.ToolNames.Contains("revit_recipe_documentation_audit")).IsTrue();

        // send_code is a built-in tool and is switched by AllowCodeExecution, not by the command map.
        await Assert.That(power.ToolNames.Contains(McpToolCatalog.SendCodeTool)).IsFalse();
        await Assert.That(power.CreatePermissions().Values.All(value => value)).IsTrue();
    }

    [Test]
    public async Task AuditIsReadOnlyAndMatchesItsBaseline()
    {
        await Assert.That(McpToolProfiles.TryGet(McpToolProfiles.Audit, out var audit)).IsTrue();
        await Assert.That(audit!.AllowModifyingCommands).IsFalse();
        await Assert.That(audit.AllowCodeExecution).IsFalse();
        await Assert.That(audit.ToolNames.Count).IsEqualTo(McpToolAccess.AuditEnabledNames.Length);
        await Assert.That(audit.ToolNames).Contains("revit_get_model_health");
        await Assert.That(audit.ToolNames.Contains("revit_set_parameter")).IsFalse();
    }

    [Test]
    public async Task DocumentationEditingAndCoordinationCarryTheirOwnSurface()
    {
        await Assert.That(McpToolProfiles.TryGet(McpToolProfiles.Documentation, out var documentation)).IsTrue();
        await Assert.That(documentation!.AllowModifyingCommands).IsTrue();
        await Assert.That(documentation.AllowCodeExecution).IsFalse();
        await Assert.That(documentation.ToolNames).Contains("revit_create_sheet");
        await Assert.That(documentation.ToolNames).Contains("revit_create_schedule");
        await Assert.That(documentation.ToolNames).Contains("revit_get_views");
        await Assert.That(documentation.ToolNames.Contains("revit_delete_elements")).IsFalse();

        await Assert.That(McpToolProfiles.TryGet(McpToolProfiles.Editing, out var editing)).IsTrue();
        await Assert.That(editing!.AllowModifyingCommands).IsTrue();
        await Assert.That(editing.AllowCodeExecution).IsFalse();
        await Assert.That(editing.ToolNames).Contains("revit_set_parameter");
        await Assert.That(editing.ToolNames).Contains("revit_create_wall");
        await Assert.That(editing.ToolNames).Contains("revit_batch");
        await Assert.That(editing.ToolNames).Contains("delete_element");
        await Assert.That(editing.ToolNames.Contains("revit_create_sheet")).IsFalse();

        await Assert.That(McpToolProfiles.TryGet(McpToolProfiles.Coordination, out var coordination)).IsTrue();
        await Assert.That(coordination!.AllowModifyingCommands).IsFalse();
        await Assert.That(coordination.AllowCodeExecution).IsFalse();
        await Assert.That(coordination.ToolNames).Contains("revit_check_clearance");
        await Assert.That(coordination.ToolNames).Contains("revit_get_linked_files");
        await Assert.That(coordination.ToolNames.Contains("revit_set_parameter")).IsFalse();
    }

    [Test]
    public async Task CustomIsTheSentinelWithoutPresetTools()
    {
        await Assert.That(McpToolProfiles.All[^1].Id).IsEqualTo(McpToolProfiles.Custom);
        await Assert.That(McpToolProfiles.TryGet(McpToolProfiles.Custom, out var custom)).IsTrue();
        await Assert.That(custom!.IsCustom).IsTrue();
        await Assert.That(custom.ToolNames.Count).IsEqualTo(0);
    }
}
