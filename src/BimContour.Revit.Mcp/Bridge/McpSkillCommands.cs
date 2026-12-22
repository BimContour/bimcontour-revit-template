using System.Text;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Mcp.Core.Bridge;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Bridge;

/// <summary>
///     The skills found in the plugin modules, exposed as bridge commands. A skill appears only
///     while the user allows it in the plugin window: the same permission gates the tool listing and
///     the invocation, so a revoked skill cannot be called by name.
/// </summary>
public sealed class McpSkillCommands
{
    private readonly McpSkillExecutor _executor;
    private readonly Func<IReadOnlyDictionary<string, bool>> _permissions;
    private readonly McpSkillCatalog _catalog;

    /// <summary>Creates the source over the skills discovered in the plugin modules.</summary>
    /// <param name="executor">Runs a skill on the Revit thread.</param>
    /// <param name="permissions">Snapshot of the user's per-skill permission switches.</param>
    /// <param name="catalog">Finds the skills the loaded plugin assemblies declare.</param>
    public McpSkillCommands(
        McpSkillExecutor executor,
        Func<IReadOnlyDictionary<string, bool>> permissions,
        McpSkillCatalog catalog)
    {
        _executor = executor ?? throw new ArgumentNullException(nameof(executor));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    /// <summary>The bridge tool name of a skill, such as <c>skill_tep_calculate</c>.</summary>
    /// <param name="skill">The registered skill.</param>
    public static string ToolName(IBimContourSkill skill)
    {
        var builder = new StringBuilder("skill_");
        foreach (var character in skill.Id.ToLowerInvariant())
            builder.Append(character is >= 'a' and <= 'z' or >= '0' and <= '9' ? character : '_');

        return builder.ToString();
    }

    /// <summary>The allowed skills as bridge descriptors, one per tool name.</summary>
    public IReadOnlyList<McpCommandDescriptor> Descriptors()
        => AllowedSkills()
            .GroupBy(ToolName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Select(skill => new McpCommandDescriptor(ToolName(skill), skill.Description, skill.IsReadOnly))
            .ToList();

    /// <summary>Looks an allowed skill up by its bridge tool name.</summary>
    /// <param name="toolName">The tool name from the request.</param>
    /// <param name="command">The command wrapping the skill, or <see langword="null" />.</param>
    public bool TryGet(string? toolName, out IRevitMcpCommand? command)
    {
        command = null;
        if (string.IsNullOrWhiteSpace(toolName)) return false;

        var skill = AllowedSkills().FirstOrDefault(candidate =>
            string.Equals(ToolName(candidate), toolName, StringComparison.OrdinalIgnoreCase));
        if (skill is null) return false;

        command = new McpSkillCommand(skill, _executor);
        return true;
    }

    /// <summary>The tool metadata of an allowed skill, for <c>tools/list</c> and request validation.</summary>
    /// <param name="toolName">The tool name from the request.</param>
    /// <param name="definition">The metadata, or <see langword="null" /> when no allowed skill matches.</param>
    public bool TryGetDefinition(string? toolName, out McpToolDefinition? definition)
    {
        definition = null;
        if (string.IsNullOrWhiteSpace(toolName)) return false;

        var skill = AllowedSkills().FirstOrDefault(candidate =>
            string.Equals(ToolName(candidate), toolName, StringComparison.OrdinalIgnoreCase));
        if (skill is null) return false;

        definition = CreateDefinition(skill);
        return true;
    }

    private static McpToolDefinition CreateDefinition(IBimContourSkill skill)
    {
        // The skill resolves its own localized description; the schema uses it for both languages.
        var text = new ToolText(skill.Description, skill.Description);

        if (skill is not IBimContourSkillWithArguments described || described.Arguments.Count == 0)
            return new McpToolDefinition(ToolName(skill), skill.IsReadOnly, text, allowUnknownArguments: true);

        var arguments = described.Arguments
            .Where(argument => !string.IsNullOrWhiteSpace(argument.Name))
            .Select(argument => new ToolArgument(
                argument.Name,

                // Skills receive every scalar normalized to a string, and a client may send an id as
                // a JSON number: the schema checks the shape (scalar or array), not the JSON type.
                argument.IsArray ? ToolArgumentType.Array : ToolArgumentType.Json,
                new ToolText(argument.Description, argument.Description),
                required: argument.Required,
                itemType: ToolArgumentType.Json))
            .ToArray();

        return arguments.Length == 0
            ? new McpToolDefinition(ToolName(skill), skill.IsReadOnly, text, allowUnknownArguments: true)
            : new McpToolDefinition(ToolName(skill), skill.IsReadOnly, text, arguments);
    }

    private IEnumerable<IBimContourSkill> AllowedSkills()
    {
        var permissions = _permissions();
        return _catalog.All()
            .Where(skill => permissions.TryGetValue(skill.Id, out var allowed) && allowed);
    }

    private sealed class McpSkillCommand : IRevitMcpCommand
    {
        private readonly IBimContourSkill _skill;
        private readonly McpSkillExecutor _executor;

        public McpSkillCommand(IBimContourSkill skill, McpSkillExecutor executor)
        {
            _skill = skill;
            _executor = executor;
        }

        public string CommandName => ToolName(_skill);

        public bool IsReadOnly => _skill.IsReadOnly;

        /// <summary>A timed-out skill whose Revit work is still queued blocks the next call.</summary>
        public bool IsBusy => _executor.IsBusy;

        public object Execute(JObject parameters, string requestId)
            => _executor.Invoke(_skill, McpSkillArgumentsFactory.Create(parameters)) ?? new { };
    }
}
