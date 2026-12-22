using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     The discovery record of one running bridge. Every Revit session publishes its own file under
///     <see cref="BridgesDirectory" />, so several open sessions (several Revit processes) are visible
///     to the stdio client at once; the single <see cref="DefaultPath" /> file stays as a compatibility
///     fallback for a client of an older version.
/// </summary>
public sealed class BridgeDiscovery
{
    /// <summary>The legacy single-file name inside the plugin data directory.</summary>
    public const string FileName = "mcp-bridge.json";

    /// <summary>Creates a discovery record.</summary>
    /// <param name="port">The port the bridge actually listens on.</param>
    /// <param name="token">The session token every request must carry.</param>
    /// <param name="processId">The Revit process id, for diagnostics and session selection.</param>
    /// <param name="revitVersion">The Revit version, when known.</param>
    /// <param name="documentTitle">The active document title, when known.</param>
    /// <param name="startedAt">When the bridge started; the newest session is «latest» for selection.</param>
    public BridgeDiscovery(
        int port,
        string token,
        int processId = 0,
        string? revitVersion = null,
        string? documentTitle = null,
        DateTimeOffset? startedAt = null)
    {
        if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("Token must not be empty.", nameof(token));

        Port = port;
        Token = token;
        ProcessId = processId;
        RevitVersion = revitVersion;
        DocumentTitle = documentTitle;
        StartedAt = startedAt ?? DateTimeOffset.Now;
    }

    /// <summary>The port the bridge listens on.</summary>
    public int Port { get; }

    /// <summary>The session token every request must carry.</summary>
    public string Token { get; }

    /// <summary>The Revit process id.</summary>
    public int ProcessId { get; }

    /// <summary>The Revit version, when known.</summary>
    public string? RevitVersion { get; }

    /// <summary>The active document title, when known.</summary>
    public string? DocumentTitle { get; }

    /// <summary>When the bridge started.</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>The stable id of this session: process id plus a token prefix.</summary>
    public string InstanceId
        => ProcessId.ToString(CultureInfo.InvariantCulture) + "-" + Token.Substring(0, Math.Min(8, Token.Length));

    /// <summary>The plugin data directory of the machine: <c>%LOCALAPPDATA%\BimContour</c>.</summary>
    public static string DefaultDirectory
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BimContour");

    /// <summary>The per-session discovery folder.</summary>
    public static string BridgesDirectory => Path.Combine(DefaultDirectory, "bridges");

    /// <summary>The legacy single discovery file path.</summary>
    public static string DefaultPath => Path.Combine(DefaultDirectory, FileName);

    /// <summary>The file this session publishes.</summary>
    public string InstanceFilePath => Path.Combine(BridgesDirectory, InstanceId + ".json");

    /// <summary>Creates a new random session token.</summary>
    public static string CreateToken() => Guid.NewGuid().ToString("N");

    /// <summary>Writes the record; readers never see a half-written file.</summary>
    /// <param name="path">The target path.</param>
    public void Save(string path)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var temporary = path + ".tmp";
        File.WriteAllText(temporary, ToJson().ToString(Formatting.Indented));

        if (File.Exists(path)) File.Delete(path);
        File.Move(temporary, path);
    }

    /// <summary>Publishes this session under the per-session discovery folder.</summary>
    /// <param name="directory">The folder to use; the plugin data folder by default.</param>
    public void SaveSession(string? directory = null)
        => Save(Path.Combine(directory ?? BridgesDirectory, InstanceId + ".json"));

    /// <summary>Removes this session's discovery file.</summary>
    /// <param name="directory">The folder to use; the plugin data folder by default.</param>
    public void DeleteSession(string? directory = null)
        => Delete(Path.Combine(directory ?? BridgesDirectory, InstanceId + ".json"));

    /// <summary>Removes the file if it exists.</summary>
    /// <param name="path">The discovery file path.</param>
    public static void Delete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception)
        {
            // A stale file is harmless: the token check rejects a client of a dead bridge.
        }
    }

    /// <summary>
    ///     Removes the legacy file only when it still describes this bridge session. With two Revit
    ///     instances the legacy file names the newest bridge; a stopping instance must not delete it.
    /// </summary>
    /// <param name="path">The discovery file path.</param>
    /// <param name="port">The port of the stopping bridge.</param>
    /// <param name="token">The session token of the stopping bridge.</param>
    public static void DeleteIfOwned(string path, int port, string token)
    {
        var current = TryLoad(path);
        if (current is null) return;
        if (current.Port != port) return;
        if (!string.Equals(current.Token, token, StringComparison.Ordinal)) return;

        Delete(path);
    }

    /// <summary>Reads the record; a missing, unreadable or malformed file yields <see langword="null" />.</summary>
    /// <param name="path">The discovery file path.</param>
    public static BridgeDiscovery? TryLoad(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

            var json = JObject.Parse(File.ReadAllText(path));
            var port = json["port"]?.Value<int>() ?? 0;
            var token = json["token"]?.Value<string>();
            if (port < 1 || port > 65535 || string.IsNullOrWhiteSpace(token)) return null;

            DateTimeOffset? startedAt = null;
            var startedText = json["startedAt"]?.Value<string>();
            if (!string.IsNullOrWhiteSpace(startedText)
                && DateTimeOffset.TryParse(startedText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                startedAt = parsed;

            return new BridgeDiscovery(
                port,
                token!,
                json["processId"]?.Value<int>() ?? 0,
                json["revitVersion"]?.Value<string>(),
                json["document"]?.Value<string>(),
                startedAt);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Loads every readable session file from the discovery folder.</summary>
    /// <param name="directory">The folder to use; the plugin data folder by default.</param>
    public static IReadOnlyList<BridgeDiscovery> LoadSessions(string? directory = null)
    {
        var folder = directory ?? BridgesDirectory;
        var sessions = new List<BridgeDiscovery>();

        try
        {
            if (!Directory.Exists(folder)) return sessions;

            foreach (var file in Directory.GetFiles(folder, "*.json"))
            {
                var session = TryLoad(file);
                if (session is not null) sessions.Add(session);
            }
        }
        catch (Exception)
        {
            // An unreadable folder simply means «no sessions known»; the caller reports it.
        }

        sessions.Sort((left, right) => right.StartedAt.CompareTo(left.StartedAt));
        return sessions;
    }

    /// <summary>The wire form of the record.</summary>
    public JObject ToJson()
        => new()
        {
            ["port"] = Port,
            ["token"] = Token,
            ["processId"] = ProcessId,
            ["revitVersion"] = RevitVersion,
            ["document"] = DocumentTitle,
            ["startedAt"] = StartedAt.ToString("O", CultureInfo.InvariantCulture)
        };
}
