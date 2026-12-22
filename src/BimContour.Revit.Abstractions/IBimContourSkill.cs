using Autodesk.Revit.UI;

namespace BimContour.Revit.Abstractions;

/// <summary>
///     A capability a plugin module offers to an AI client through the MCP bridge. The skill runs on
///     the Revit thread and receives its arguments as a JSON object; the result is JSON text.
/// </summary>
/// <remarks>
///     The MCP bridge finds the skills by scanning the plugin assemblies already loaded into the Revit
///     process: an implementation needs a public constructor without parameters and must not register
///     anywhere. The constructor stays side-effect free — the bridge calls it while building the tool
///     list. A skill that needs module services resolves them from its own module host inside
///     <see cref="Execute" />; a skill with constructor-injected services is registered explicitly in
///     <see cref="BimContourSkillRegistry" /> instead.
/// </remarks>
public interface IBimContourSkill
{
    /// <summary>Stable identifier, unique across the installed modules, such as <c>tep.calculate</c>.</summary>
    string Id { get; }

    /// <summary>Localized plugin name shown in the MCP window and in the tool text.</summary>
    string Plugin { get; }

    /// <summary>Localized skill name.</summary>
    string Name { get; }

    /// <summary>Localized description an AI client reads in <c>tools/list</c>.</summary>
    string Description { get; }

    /// <summary>Whether the skill only reads the model and runs without the Revit confirmation dialog.</summary>
    bool IsReadOnly { get; }

    /// <summary>Executes the skill on the Revit thread.</summary>
    /// <param name="application">The live UI application.</param>
    /// <param name="arguments">The tool arguments, normalized by the bridge; never null.</param>
    /// <returns>An object the bridge serializes into the JSON-RPC result: a record, an anonymous type or a dictionary.</returns>
    object Execute(UIApplication application, BimContourSkillArguments arguments);
}
