using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace BimContour.Revit.Operations.Core;

/// <summary>Conflict policies understood by operation preflight.</summary>
public static class OperationPreflightPolicies
{
    public const string Abort = "abort";
    public const string Skip = "skip";
    public const string Review = "review";

    /// <summary>Normalizes an input policy; unknown/no policy falls back to the safe Abort.</summary>
    public static string Normalize(string? value)
    {
        var normalized = (value ?? string.Empty).Trim().ToLowerInvariant();
        return normalized is Skip or Review ? normalized : Abort;
    }
}

/// <summary>One stable reason a target cannot be edited safely.</summary>
public sealed class OperationPreflightIssue
{
    public OperationPreflightIssue(string code, string? message = null)
    {
        Code = string.IsNullOrWhiteSpace(code) ? "constraint" : code;
        Message = message ?? string.Empty;
    }

    public string Code { get; set; }
    public string Message { get; set; }
}

/// <summary>Preflight verdict for one requested target.</summary>
public sealed class OperationPreflightTarget
{
    public string StableId { get; set; } = string.Empty;
    public string DisplayId { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public List<OperationPreflightIssue> Issues { get; set; } = new();
    public bool IsBlocked => Issues.Count > 0;
}

/// <summary>
///     Per-target preflight report. A blocked target is never silently edited: Abort refuses the
///     whole call, Skip excludes blocked targets, and Review only allows the preview/approval route
///     and excludes blocked targets from the write. No branch borrows or unpins anything.
/// </summary>
public sealed class OperationPreflightReport
{
    private string? _fingerprint;

    public string Policy { get; set; } = OperationPreflightPolicies.Abort;
    public List<OperationPreflightTarget> Targets { get; set; } = new();
    public int TargetCount => Targets.Count;
    public int BlockedCount => Targets.Count(target => target.IsBlocked);
    public int ReadyCount => Targets.Count(target => !target.IsBlocked);
    public bool HasBlocking => BlockedCount > 0;

    /// <summary>Deterministic fingerprint of the policy and per-target reasons, safe for a ticket.</summary>
    public string Fingerprint => _fingerprint ??= OperationJson.Sha256(OperationJson.Canonicalize(ToJson()));

    /// <summary>Whether a target with the stable identity is blocked.</summary>
    public bool IsBlocked(string stableId)
        => Targets.Any(target => target.IsBlocked && string.Equals(target.StableId, stableId, StringComparison.Ordinal));

    /// <summary>JSON representation attached to preview, errors and MCP envelopes.</summary>
    public JsonObject ToJson()
    {
        var targets = new JsonArray();
        foreach (var target in Targets)
        {
            var issues = new JsonArray();
            foreach (var issue in target.Issues)
                issues.Add(new JsonObject { ["code"] = issue.Code, ["message"] = issue.Message });
            targets.Add(new JsonObject
            {
                ["stableId"] = target.StableId,
                ["displayId"] = target.DisplayId,
                ["label"] = target.Label,
                ["blocked"] = target.IsBlocked,
                ["issues"] = issues
            });
        }
        return new JsonObject
        {
            ["policy"] = Policy,
            ["hasBlocking"] = HasBlocking,
            ["readyCount"] = ReadyCount,
            ["blockedCount"] = BlockedCount,
            ["targets"] = targets
        };
    }

    /// <summary>Invalidates the cached fingerprint after mutating the report.</summary>
    public void InvalidateFingerprint() => _fingerprint = null;
}

/// <summary>Result of re-reading the live model against a preview baseline.</summary>
public sealed class OperationStaleTarget
{
    public OperationStaleTarget(string stableId, string reason)
    {
        StableId = stableId;
        Reason = reason;
    }

    public string StableId { get; set; }

    /// <summary>Stable reason such as value_changed, element_deleted, target_set_changed.</summary>
    public string Reason { get; set; }
}

/// <summary>Freshness verdict checked before a preview ticket is allowed to commit.</summary>
public sealed class OperationFreshness
{
    private OperationFreshness(bool isFresh, IReadOnlyList<OperationStaleTarget> mismatches)
    {
        IsFresh = isFresh;
        Mismatches = mismatches;
    }

    public bool IsFresh { get; }
    public IReadOnlyList<OperationStaleTarget> Mismatches { get; }

    public static OperationFreshness Fresh { get; } = new(true, Array.Empty<OperationStaleTarget>());

    public static OperationFreshness Stale(params OperationStaleTarget[] mismatches)
        => new(false, mismatches ?? Array.Empty<OperationStaleTarget>());

    public static OperationFreshness Stale(IEnumerable<OperationStaleTarget> mismatches)
        => new(false, (mismatches ?? throw new ArgumentNullException(nameof(mismatches))).ToList().AsReadOnly());
}

/// <summary>
///     Proof that an input/document was previewed. The opaque State is the operation's baseline
///     snapshot; it never leaves the process or gets serialized. MCP stores this ticket behind the
///     single-use approval token, while a reviewed ribbon flow passes it directly to commit.
/// </summary>
public sealed class OperationPreviewTicket
{
    internal OperationPreviewTicket(
        OperationId operationId,
        string inputFingerprint,
        string? documentKey,
        string previewId,
        string? preflightFingerprint,
        object? state,
        DateTime expiresUtc)
    {
        OperationId = operationId;
        InputFingerprint = inputFingerprint;
        DocumentKey = documentKey;
        PreviewId = previewId;
        PreflightFingerprint = preflightFingerprint;
        State = state;
        ExpiresUtc = expiresUtc;
    }

    public OperationId OperationId { get; }
    public string InputFingerprint { get; }
    public string? DocumentKey { get; }
    public string PreviewId { get; }
    public string? PreflightFingerprint { get; }
    internal object? State { get; }
    public DateTime ExpiresUtc { get; }
}
