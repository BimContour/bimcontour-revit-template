#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BimContour.Revit.Ui;

namespace BimContour.Revit.Mcp.Ported;

/// <summary>How much of a command's params the audit log keeps.</summary>
public enum AuditParamsMode
{
    /// <summary>Default: only the SHA-256 of the canonical params.</summary>
    Hash,

    /// <summary>Keys and non-string values; every string value is replaced.</summary>
    Redacted,

    /// <summary>The params as sent.</summary>
    Full,
}

/// <summary>Parsed <c>revit-mcp-audit.json</c>; <see cref="Errors"/> lists entries that fell back to a default.</summary>
public sealed record AuditSettings(
    bool Enabled,
    string Directory,
    bool IncludeReads,
    AuditParamsMode LogParams,
    VerifyFailureMode VerifyFailure,
    IReadOnlyList<string> Errors,
    MutationMode MutationMode = MutationMode.Direct,
    bool ConfirmDeletes = false);

/// <summary>
/// Reads <c>BimContour\Mcp\revit-mcp-audit.json</c>. No file means the defaults: audit ON, writes
/// only, params hashed, read-back failures reported but not fatal, writes need no preview.
/// <code>{ "enabled": true, "dir": null, "includeReads": false, "logParams": "hash", "verifyFailure": "report", "mutationMode": "direct", "deleteSideEffects": "report" }</code>
/// A bad value falls back to its default and is reported; it never disables the add-in.
/// </summary>
public static class AuditConfig
{
    public const string FileName = "revit-mcp-audit.json";

    public static string DefaultDirectory => Path.Combine(
        BimContourPaths.ForPlugin("Mcp"), "audit");

    public static AuditSettings Load()
    {
        var path = Path.Combine(BimContourPaths.ForPlugin("Mcp"), FileName);
        if (!File.Exists(path)) return Parse(null);
        try { return Parse(File.ReadAllText(path)); }
        catch (Exception ex) { return Parse(null) with { Errors = new[] { $"{FileName} could not be read: {ex.Message}" } }; }
    }

    /// <summary>Pure parser (unit-tested). Null or empty text means defaults.</summary>
    public static AuditSettings Parse(string? json)
    {
        var errors = new List<string>();
        bool enabled = true, includeReads = false;
        string dir = DefaultDirectory;
        var logParams = AuditParamsMode.Hash;
        var verify = VerifyFailureMode.Report;
        var mutation = MutationMode.Direct;
        var confirmDeletes = false;

        if (!string.IsNullOrWhiteSpace(json))
        {
            JsonDocument? doc = null;
            try { doc = JsonDocument.Parse(json!); }
            catch (JsonException ex) { errors.Add($"{FileName} is not valid JSON ({ex.Message}); using defaults"); }

            if (doc is not null)
            {
                using (doc)
                {
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                        errors.Add($"{FileName} must be a JSON object; using defaults");
                    else
                    {
                        enabled = Bool(root, "enabled", true, errors);
                        includeReads = Bool(root, "includeReads", false, errors);

                        if (root.TryGetProperty("dir", out var d) && d.ValueKind != JsonValueKind.Null)
                        {
                            if (d.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(d.GetString()))
                                dir = Environment.ExpandEnvironmentVariables(d.GetString()!.Trim());
                            else errors.Add("\"dir\" must be a non-empty string or null; using the default folder");
                        }

                        logParams = Choice(root, "logParams", AuditParamsMode.Hash, errors, new Dictionary<string, AuditParamsMode>
                        {
                            ["hash"] = AuditParamsMode.Hash,
                            ["redacted"] = AuditParamsMode.Redacted,
                            ["full"] = AuditParamsMode.Full,
                        });
                        verify = Choice(root, "verifyFailure", VerifyFailureMode.Report, errors, new Dictionary<string, VerifyFailureMode>
                        {
                            ["report"] = VerifyFailureMode.Report,
                            ["error"] = VerifyFailureMode.Error,
                        });
                        mutation = Choice(root, "mutationMode", MutationMode.Direct, errors, new Dictionary<string, MutationMode>
                        {
                            ["direct"] = MutationMode.Direct,
                            ["preview_required"] = MutationMode.PreviewRequired,
                        });
                        confirmDeletes = Choice(root, "deleteSideEffects", false, errors, new Dictionary<string, bool>
                        {
                            ["report"] = false,
                            ["confirm"] = true,
                        });
                    }
                }
            }
        }
        return new AuditSettings(enabled, dir, includeReads, logParams, verify, errors, mutation, confirmDeletes);
    }

    private static bool Bool(JsonElement root, string key, bool def, List<string> errors)
    {
        if (!root.TryGetProperty(key, out var v)) return def;
        if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean();
        errors.Add($"\"{key}\" must be true or false; using {def.ToString().ToLowerInvariant()}");
        return def;
    }

    private static T Choice<T>(JsonElement root, string key, T def, List<string> errors, Dictionary<string, T> map)
    {
        if (!root.TryGetProperty(key, out var v)) return def;
        if (v.ValueKind == JsonValueKind.String && map.TryGetValue(v.GetString()!.Trim().ToLowerInvariant(), out var t))
            return t;
        errors.Add($"\"{key}\" must be one of {string.Join(", ", map.Keys)}; using the default");
        return def;
    }
}
