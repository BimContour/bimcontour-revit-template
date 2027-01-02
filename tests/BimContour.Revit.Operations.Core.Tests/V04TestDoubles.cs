using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations.Core.Tests;

internal sealed class ScenarioTarget
{
    public long Id { get; set; }
    public string UniqueId { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public bool Pinned { get; set; }

    /// <summary>Simulates a dynamic constraint (ownership, worksharing, etc.).</summary>
    public string? BlockedReason { get; set; }

    public ScenarioTarget Clone() => new()
    {
        Id = Id,
        UniqueId = UniqueId,
        Value = Value,
        Pinned = Pinned,
        BlockedReason = BlockedReason
    };
}

internal sealed class ScenarioTransaction : IOperationTransaction
{
    private readonly ScenarioRuntime _runtime;
    private readonly Dictionary<long, ScenarioTarget> _before;
    private readonly bool _commitSucceeds;

    public ScenarioTransaction(ScenarioRuntime runtime, bool commitSucceeds)
    {
        _runtime = runtime;
        _before = runtime.Targets.ToDictionary(pair => pair.Key, pair => pair.Value.Clone());
        _commitSucceeds = commitSucceeds;
        IsActive = true;
    }

    public bool IsActive { get; private set; }
    public string? FailureDetail => _commitSucceeds ? null : "ForcedFailure";
    public bool CommitCalled { get; private set; }

    public bool Commit()
    {
        CommitCalled = true;
        if (!_commitSucceeds) return false;
        IsActive = false;
        return true;
    }

    public void Rollback()
    {
        if (!IsActive) return;
        _runtime.Targets.Clear();
        foreach (var pair in _before) _runtime.Targets[pair.Key] = pair.Value.Clone();
        IsActive = false;
    }

    public void Dispose() => Rollback();
}

internal sealed class ScenarioRuntime : IOperationRuntime, IOperationHistoryRuntime
{
    public Dictionary<long, ScenarioTarget> Targets { get; } = new();
    public string? DocumentKey { get; set; } = "C:\\models\\scenario-a.rvt";
    public bool HasDocument { get; set; } = true;
    public bool ReadOnly { get; set; }
    public bool CommitSucceeds { get; set; } = true;
    public int BeginCount { get; private set; }
    public List<ScenarioTransaction> Transactions { get; } = new();
    public List<OperationHistoryEntry> History { get; } = new();
    public List<OperationAuditRecord> Audit { get; } = new();

    public OperationDocumentInfo GetActiveDocument() => new(HasDocument ? DocumentKey : null, ReadOnly);

    public IOperationTransaction BeginTransaction(OperationMetadata metadata, bool preview)
    {
        BeginCount++;
        var transaction = new ScenarioTransaction(this, CommitSucceeds);
        Transactions.Add(transaction);
        return transaction;
    }

    public object? CreateNativeContext(OperationCallContext context) => this;
    public void WriteAudit(OperationAuditRecord record) => Audit.Add(record);
    public void WriteHistory(OperationHistoryEntry entry) => History.Add(entry);
}

internal sealed class PlannedInput
{
    public long[] ElementIds { get; set; } = Array.Empty<long>();
    public string Value { get; set; } = string.Empty;
    public string ConflictPolicy { get; set; } = OperationPreflightPolicies.Abort;
    public string[] ExcludedUniqueIds { get; set; } = Array.Empty<string>();
}

internal sealed class PlannedItem
{
    public long ElementId { get; set; }
    public string UniqueId { get; set; } = string.Empty;
    public string Outcome { get; set; } = "skipped";
    public string? Reason { get; set; }
    public string? Before { get; set; }
    public string? Proposed { get; set; }
}

internal sealed class PlannedResult
{
    public List<PlannedItem> Items { get; set; } = new();
}

/// <summary>Pure preview/preflight/exclusion test operation over <see cref="ScenarioRuntime"/>.</summary>
internal sealed class PlannedSetOperation :
    IOperation<PlannedInput, PlannedResult>,
    IVerifiableOperation<PlannedInput, PlannedResult>,
    IOperationPreview<PlannedInput, PlannedResult>,
    IPreflightOperation<PlannedInput>,
    IExcludableOperation<PlannedInput>
{
    public static readonly OperationId PlannedId = OperationId.Parse("tests.planned_set");
    public static OperationMetadata PlannedMetadata => new(PlannedId, "Planned set", "Planned scenario write.", OperationKind.ModelWrite);

    public OperationMetadata Metadata => PlannedMetadata;

    public OperationValidationResult Validate(PlannedInput input, OperationValidationContext context)
        => input is not null && input.ElementIds.Length > 0 && input.Value is not null
            ? OperationValidationResult.Success
            : OperationValidationResult.Invalid("input", "Invalid planned input.");

    public OperationPreflightReport Inspect(PlannedInput input, OperationCallContext context)
    {
        var runtime = Runtime(context);
        var excluded = new HashSet<string>(input.ExcludedUniqueIds ?? Array.Empty<string>(), StringComparer.Ordinal);
        var targets = new List<OperationPreflightTarget>();
        foreach (var rawId in input.ElementIds)
        {
            runtime.Targets.TryGetValue(rawId, out var target);
            var stable = target?.UniqueId ?? "missing:" + rawId;
            if (excluded.Contains(stable)) continue;
            var verdict = new OperationPreflightTarget
            {
                StableId = stable,
                DisplayId = rawId.ToString(),
                Label = target is null ? "Element " + rawId : "Target " + target.UniqueId
            };
            if (target is null) verdict.Issues.Add(new OperationPreflightIssue("element_not_found"));
            else if (target.Pinned) verdict.Issues.Add(new OperationPreflightIssue("element_pinned"));
            if (!string.IsNullOrEmpty(target?.BlockedReason))
                verdict.Issues.Add(new OperationPreflightIssue(target!.BlockedReason!));
            targets.Add(verdict);
        }
        return new OperationPreflightReport
        {
            Policy = OperationPreflightPolicies.Normalize(input.ConflictPolicy),
            Targets = targets
        };
    }

    public object? CaptureBaseline(PlannedInput input, OperationCallContext context)
    {
        var runtime = Runtime(context);
        var baseline = new Dictionary<long, ScenarioTarget>();
        foreach (var rawId in input.ElementIds)
        {
            if (!runtime.Targets.TryGetValue(rawId, out var target)) continue;
            var preflight = context.PreflightReport;
            if (preflight is not null && preflight.IsBlocked(target.UniqueId)) continue;
            if ((input.ExcludedUniqueIds ?? Array.Empty<string>()).Contains(target.UniqueId, StringComparer.Ordinal)) continue;
            baseline[rawId] = target.Clone();
        }
        return baseline;
    }

    public OperationChangeSet DescribeChanges(PlannedInput input, object? baseline, PlannedResult result, OperationCallContext context)
    {
        var set = new OperationChangeSet();
        foreach (var item in result.Items)
        {
            if (item.Outcome == "unchanged") continue;
            set.Changes.Add(new OperationChange
            {
                Kind = item.Outcome == "changed" ? OperationChangeKind.Changed : OperationChangeKind.Skipped,
                StableId = item.UniqueId,
                DisplayId = item.ElementId.ToString(),
                TargetType = "test_parameter",
                TargetName = "Comments",
                Before = item.Before,
                Proposed = item.Proposed,
                Reason = item.Reason
            });
        }
        set.Coverage = OperationChangeCoverage.Partial;
        set.Limitations.Add("Geometry and dependent elements are not evaluated.");
        return set;
    }

    public OperationFreshness CheckFreshness(PlannedInput input, object? baseline, OperationCallContext context)
    {
        if (baseline is not Dictionary<long, ScenarioTarget> saved) return OperationFreshness.Fresh;
        var runtime = Runtime(context);
        var mismatches = new List<OperationStaleTarget>();
        foreach (var pair in saved)
        {
            if (!runtime.Targets.TryGetValue(pair.Key, out var live))
            {
                mismatches.Add(new OperationStaleTarget(pair.Value.UniqueId, "element_deleted"));
                continue;
            }
            if (!string.Equals(live.UniqueId, pair.Value.UniqueId, StringComparison.Ordinal))
            {
                mismatches.Add(new OperationStaleTarget(pair.Value.UniqueId, "target_set_changed"));
                continue;
            }
            if (!string.Equals(live.Value, pair.Value.Value, StringComparison.Ordinal))
                mismatches.Add(new OperationStaleTarget(pair.Value.UniqueId, "value_changed"));
        }
        return mismatches.Count == 0 ? OperationFreshness.Fresh : OperationFreshness.Stale(mismatches);
    }

    public PlannedInput WithExcludedTargets(PlannedInput input, IReadOnlyCollection<string> stableTargetIds)
    {
        var excluded = new HashSet<string>(input.ExcludedUniqueIds ?? Array.Empty<string>(), StringComparer.Ordinal);
        foreach (var id in stableTargetIds) excluded.Add(id);
        return new PlannedInput
        {
            ElementIds = (long[])input.ElementIds.Clone(),
            Value = input.Value,
            ConflictPolicy = input.ConflictPolicy,
            ExcludedUniqueIds = excluded.ToArray()
        };
    }

    public PlannedResult Execute(PlannedInput input, OperationCallContext context)
    {
        var runtime = Runtime(context);
        var excluded = new HashSet<string>(input.ExcludedUniqueIds ?? Array.Empty<string>(), StringComparer.Ordinal);
        var blocked = new Dictionary<string, string>(StringComparer.Ordinal);
        if (context.PreflightReport is { } report)
        {
            foreach (var target in report.Targets)
                if (target.IsBlocked) blocked[target.StableId] = target.Issues[0].Code;
        }
        var result = new PlannedResult();
        foreach (var rawId in input.ElementIds)
        {
            context.ThrowIfCancellationRequested();
            runtime.Targets.TryGetValue(rawId, out var target);
            var stable = target?.UniqueId ?? "missing:" + rawId;
            if (excluded.Contains(stable)) continue;
            var item = new PlannedItem { ElementId = rawId, UniqueId = target?.UniqueId ?? string.Empty };

            if (blocked.TryGetValue(stable, out var reason))
            {
                item.Reason = reason;
            }
            else if (target is null)
            {
                item.Reason = "element_not_found";
            }
            else
            {
                item.Before = target.Value;
                if (string.Equals(target.Value, input.Value, StringComparison.Ordinal))
                {
                    item.Outcome = "unchanged";
                    item.Proposed = input.Value;
                }
                else
                {
                    target.Value = input.Value;
                    item.Outcome = "changed";
                    item.Proposed = input.Value;
                }
            }
            result.Items.Add(item);
        }
        return result;
    }

    public OperationVerification Verify(PlannedInput input, PlannedResult result, OperationCallContext context)
    {
        var runtime = Runtime(context);
        foreach (var item in result.Items.Where(item => item.Outcome == "changed"))
        {
            if (!runtime.Targets.TryGetValue(item.ElementId, out var target)
                || !string.Equals(target.Value, input.Value, StringComparison.Ordinal))
                return OperationVerification.Fail("The committed value could not be read back.");
        }
        return OperationVerification.Pass("Committed values were read back.");
    }

    private static ScenarioRuntime Runtime(OperationCallContext context)
        => context.NativeContext as ScenarioRuntime
           ?? throw new InvalidOperationException("The scenario runtime was not provided.");

    public static OperationRegistration Register(bool exposed = false)
        => OperationRegistration.Create(new PlannedSetOperation(), new OperationRegistrationOptions { ExposeToMcp = exposed });
}
