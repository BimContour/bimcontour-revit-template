#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BimContour.Revit.Ui;

namespace BimContour.Revit.Mcp.Ported;

/// <summary>Resolved pack list, plus anything in the config that could not be used.</summary>
public sealed record PackConfigResult(
    IReadOnlyList<(string Entry, string FullPath)> Packs,
    IReadOnlyList<string> Errors);

/// <summary>
/// Reads <c>BimContour\Mcp\revit-mcp-packs.json</c>:
/// <code>{ "packs": [ "Packs\\MyPack.dll" ] }</code>
/// Opt-in: no file, <c>"enabled": false</c>, or an empty list means no pack is loaded. Relative
/// paths resolve against the same folder. A malformed file loads nothing and reports why — it
/// never takes the add-in down.
/// </summary>
public static class PackConfig
{
    public const string FileName = "revit-mcp-packs.json";

    /// <summary>The folder that holds the config and is the base for relative pack paths.</summary>
    public static string Folder => BimContourPaths.ForPlugin("Mcp");

    /// <summary>Null when the file does not exist — the normal, pack-free case.</summary>
    public static PackConfigResult? Load()
    {
        var folder = Folder;
        var path = Path.Combine(folder, FileName);
        if (!File.Exists(path)) return null;
        try
        {
            return Parse(File.ReadAllText(path), folder);
        }
        catch (Exception ex)
        {
            return new PackConfigResult(Array.Empty<(string, string)>(),
                new[] { $"{FileName} could not be read: {ex.Message}" });
        }
    }

    /// <summary>Parses the config; path arithmetic only, no file system access.</summary>
    public static PackConfigResult Parse(string json, string baseFolder)
    {
        var packs = new List<(string, string)>();
        var errors = new List<string>();

        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException ex)
        {
            errors.Add($"{FileName} is not valid JSON: {ex.Message}");
            return new PackConfigResult(packs, errors);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{FileName} must be a JSON object");
                return new PackConfigResult(packs, errors);
            }

            if (root.TryGetProperty("enabled", out var en) && en.ValueKind == JsonValueKind.False)
                return new PackConfigResult(packs, errors);

            if (!root.TryGetProperty("packs", out var list))
                return new PackConfigResult(packs, errors);
            if (list.ValueKind != JsonValueKind.Array)
            {
                errors.Add("\"packs\" must be an array of DLL paths");
                return new PackConfigResult(packs, errors);
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var i = 0;
            foreach (var item in list.EnumerateArray())
            {
                var label = $"packs[{i++}]";
                if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                {
                    errors.Add($"{label} must be a non-empty string");
                    continue;
                }

                var entry = item.GetString()!.Trim();
                if (!entry.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"{label} '{entry}' is not a .dll");
                    continue;
                }

                string full;
                try
                {
                    full = Path.GetFullPath(Path.IsPathRooted(entry) ? entry : Path.Combine(baseFolder, entry));
                }
                catch (Exception ex)
                {
                    errors.Add($"{label} '{entry}' is not a valid path: {ex.Message}");
                    continue;
                }

                if (seen.Add(full)) packs.Add((entry, full));
            }
        }

        return new PackConfigResult(packs, errors);
    }
}
