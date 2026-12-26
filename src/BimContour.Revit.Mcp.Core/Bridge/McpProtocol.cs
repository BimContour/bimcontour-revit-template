using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>Protocol versions explicitly supported by the stdio server and its negotiation rule.</summary>
public static class McpProtocol
{
    /// <summary>The version returned when a client requests an unknown or missing revision.</summary>
    public const string FallbackVersion = "2024-11-05";

    /// <summary>All revisions this server implements, newest first.</summary>
    public static readonly IReadOnlyList<string> SupportedVersions = new[]
    {
        "2025-11-25",
        "2025-06-18",
        "2025-03-26",
        "2024-11-05"
    };

    /// <summary>
    ///     Echoes a supported client revision. An unknown or missing revision is answered with the
    ///     oldest universally supported revision rather than blindly echoing a version the server
    ///     does not implement.
    /// </summary>
    public static string Negotiate(string? requested)
        => requested is not null && SupportedVersions.Contains(requested, StringComparer.Ordinal)
            ? requested
            : FallbackVersion;
}

/// <summary>
///     Stable fingerprint of what the MCP client can currently see and call. It covers the complete
///     command descriptors (including input schema, annotations and read-only flag) and the per-session
///     code-execution capability. Any change must trigger <c>notifications/tools/list_changed</c>.
/// </summary>
public static class McpToolCatalogFingerprint
{
    public static string Compute(JArray? commands, bool codeEnabled)
        => new JObject
        {
            ["codeExecution"] = codeEnabled,
            ["commands"] = commands?.DeepClone() ?? new JArray()
        }.ToString(Newtonsoft.Json.Formatting.None);
}
