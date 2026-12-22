namespace BimContour.Revit.Abstractions;

/// <summary>
///     Session facts a skill needs outside an invocation: the Revit interface language. The MCP
///     plugin sets the flag before it lists or calls any skill, and a skill resolves its texts from
///     it in the property getters.
/// </summary>
public static class BimContourSkillContext
{
    /// <summary>Whether Revit runs with the Russian interface; false until the MCP plugin sets it.</summary>
    public static bool IsRussian { get; set; }

    /// <summary>Picks the text of the session language, for errors a skill reports to the agent.</summary>
    /// <param name="russian">The Russian text.</param>
    /// <param name="english">The English text.</param>
    public static string Text(string russian, string english) => IsRussian ? russian : english;
}
