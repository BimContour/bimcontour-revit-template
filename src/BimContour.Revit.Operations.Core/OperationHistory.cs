using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace BimContour.Revit.Operations.Core;

/// <summary>Stable outcome labels of a local operation history record.</summary>
public static class OperationHistoryOutcomes
{
    public const string Completed = "completed";
    public const string Previewed = "previewed";
    public const string Committed = "committed";
    public const string PartiallyCommitted = "partially_committed";
    public const string RolledBack = "rolled_back";
    public const string VerificationFailed = "verification_failed";
    public const string Cancelled = "cancelled";
    public const string Refused = "refused";
    public const string Failed = "failed";
    public const string Unknown = "unknown";
}

/// <summary>
///     Redacted local history line. It deliberately has no raw input, output, parameter value,
///     document path or error message: only hashes, ids, counts, verification status and codes.
/// </summary>
public sealed class OperationHistoryEntry
{
    public string Id { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public string OperationId { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Outcome { get; set; } = OperationHistoryOutcomes.Failed;
    public string? ErrorCode { get; set; }
    public string? PreviewId { get; set; }
    public string? ApprovalState { get; set; }
    public bool IsReadOnly { get; set; }
    public bool Preview { get; set; }
    public bool Executed { get; set; }
    public bool Committed { get; set; }
    public bool RolledBack { get; set; }
    public bool PartiallyCommitted { get; set; }
    public int ChangedCount { get; set; }
    public int AddedCount { get; set; }
    public int DeletedCount { get; set; }
    public int SkippedCount { get; set; }
    public bool CountsKnown { get; set; }
    public string? VerificationStatus { get; set; }
    public long DurationMs { get; set; }
    public string? DocumentHash { get; set; }
    public string? InputHash { get; set; }

    /// <summary>Creates a record for an outcome whose final result is no longer observable.</summary>
    public static OperationHistoryEntry UnknownOutcome(
        OperationId operationId,
        OperationInvocationSource source,
        DateTime timestampUtc,
        string? requestId,
        long durationMs,
        string? documentHash = null,
        string? inputHash = null)
        => new()
        {
            Id = string.IsNullOrWhiteSpace(requestId) ? "hist-" + Guid.NewGuid().ToString("N").Substring(0, 12) : requestId!,
            TimestampUtc = timestampUtc,
            OperationId = operationId.ToString(),
            Source = source.ToString().ToLowerInvariant(),
            Outcome = OperationHistoryOutcomes.Unknown,
            Executed = true,
            ErrorCode = "outcome_unknown",
            DurationMs = Math.Max(0, durationMs),
            DocumentHash = documentHash,
            InputHash = inputHash
        };

    /// <summary>Maps an execution result to a history outcome.</summary>
    public static string Classify(OperationExecutionResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));
        if (result.PartiallyCommitted) return OperationHistoryOutcomes.PartiallyCommitted;
        if (result.Status == OperationExecutionStatus.Previewed) return OperationHistoryOutcomes.Previewed;
        if (result.Status == OperationExecutionStatus.Cancelled) return OperationHistoryOutcomes.Cancelled;
        if (result.Committed)
            return result.Verification?.IsFailed == true
                ? OperationHistoryOutcomes.VerificationFailed
                : OperationHistoryOutcomes.Committed;
        if (result.Status == OperationExecutionStatus.Succeeded) return OperationHistoryOutcomes.Completed;
        if (result.RolledBack) return OperationHistoryOutcomes.RolledBack;
        return result.Executed ? OperationHistoryOutcomes.Failed : OperationHistoryOutcomes.Refused;
    }
}

/// <summary>
///     Append-only local JSONL operation history under a caller-selected directory (the platform
///     uses &lt;public data&gt;/Host/operations). Files are one per UTC day and are pruned after the
///     retention window on every append. Writes are fail-open for the caller.
/// </summary>
public sealed class OperationHistoryFile
{
    public const int DefaultRetentionDays = 30;
    public const int DefaultMaxEntries = 2000;
    private readonly object _sync = new();
    private readonly string _directory;
    private readonly int _retentionDays;
    private readonly Func<DateTime> _clock;

    public OperationHistoryFile(string directory, int retentionDays = DefaultRetentionDays, Func<DateTime>? clock = null)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A history directory is required.", nameof(directory));
        if (retentionDays < 1) throw new ArgumentOutOfRangeException(nameof(retentionDays));
        _directory = directory;
        _retentionDays = retentionDays;
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    public string Directory => _directory;
    public int RetentionDays => _retentionDays;

    /// <summary>Appends one redacted record and prunes expired daily files. Returns false on I/O error.</summary>
    public bool TryAppend(OperationHistoryEntry entry)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));
        try
        {
            lock (_sync)
            {
                System.IO.Directory.CreateDirectory(_directory);
                PruneCore(_clock());
                var day = entry.TimestampUtc == default ? _clock() : entry.TimestampUtc;
                var file = Path.Combine(_directory, "operations-" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jsonl");
                File.AppendAllText(file, JsonSerializer.Serialize(entry, OperationJson.Options) + "\n", new UTF8Encoding(false));
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Deletes daily history files older than the retention window.</summary>
    public int Prune()
    {
        try
        {
            lock (_sync) return PruneCore(_clock());
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Reads up to maxEntries newest-first records, ignoring corrupt lines.</summary>
    public IReadOnlyList<OperationHistoryEntry> ReadRecent(int maxEntries = OperationHistoryFile.DefaultMaxEntries)
    {
        if (maxEntries <= 0) return Array.Empty<OperationHistoryEntry>();
        var entries = new List<OperationHistoryEntry>();
        string[] files;
        try
        {
            if (!System.IO.Directory.Exists(_directory)) return entries;
            files = System.IO.Directory.GetFiles(_directory, "operations-*.jsonl")
                .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch
        {
            return entries;
        }

        foreach (var file in files)
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(file);
            }
            catch
            {
                continue;
            }

            for (var index = lines.Length - 1; index >= 0 && entries.Count < maxEntries; index--)
            {
                if (string.IsNullOrWhiteSpace(lines[index])) continue;
                try
                {
                    var entry = JsonSerializer.Deserialize<OperationHistoryEntry>(lines[index], OperationJson.Options);
                    if (entry is not null) entries.Add(entry);
                }
                catch
                {
                    // A damaged line never hides the remaining history.
                }
            }
            if (entries.Count >= maxEntries) break;
        }
        return entries;
    }

    private int PruneCore(DateTime nowUtc)
    {
        var removed = 0;
        if (!System.IO.Directory.Exists(_directory)) return 0;
        var cutoff = nowUtc.Date.AddDays(-_retentionDays);
        foreach (var file in System.IO.Directory.GetFiles(_directory, "operations-*.jsonl"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var dateText = name.StartsWith("operations-", StringComparison.Ordinal) ? name.Substring("operations-".Length) : string.Empty;
            if (!DateTime.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day)) continue;
            if (day.Date >= cutoff) continue;
            try
            {
                File.Delete(file);
                removed++;
            }
            catch
            {
                // Retention is best-effort and never breaks the operation.
            }
        }
        return removed;
    }
}
