using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations.Core.Tests;

public sealed class OperationPreviewPreflightTests
{
    private sealed class Harness
    {
        public Harness(bool expose = false)
        {
            Registry.Register("tests", new[] { PlannedSetOperation.Register(expose) });
            Runtime.Targets[1] = new ScenarioTarget { Id = 1, UniqueId = "uid-1", Value = "old-secret" };
            Runtime.Targets[2] = new ScenarioTarget { Id = 2, UniqueId = "uid-2", Value = "new-secret" };
            Runtime.Targets[3] = new ScenarioTarget { Id = 3, UniqueId = "uid-3", Value = "old-3" };
            Approvals = new OperationApprovalStore(TimeSpan.FromMinutes(5), () => Now);
            Dispatcher = new OperationDispatcher(Registry, Runtime, Approvals, () => Now);
        }

        public DateTime Now { get; set; } = new(2027, 1, 2, 3, 0, 0, DateTimeKind.Utc);
        public OperationRegistry Registry { get; } = new();
        public ScenarioRuntime Runtime { get; } = new();
        public OperationApprovalStore Approvals { get; }
        public OperationDispatcher Dispatcher { get; }

        public PlannedInput Input(string value = "new-secret", string policy = "abort") => new()
        {
            ElementIds = new long[] { 1, 2, 3 },
            Value = value,
            ConflictPolicy = policy
        };

        public OperationExecutionResult Preview(PlannedInput input, OperationInvocationSource source = OperationInvocationSource.Ribbon)
            => Dispatcher.Execute(new OperationRequest(PlannedSetOperation.PlannedId, input)
            {
                Source = source,
                Preview = true,
                RequestId = "preview-run"
            });

        public OperationExecutionResult Commit(PlannedInput input, OperationPreviewTicket? ticket = null, OperationInvocationSource source = OperationInvocationSource.Ribbon, string? approvalToken = null)
            => Dispatcher.Execute(new OperationRequest(PlannedSetOperation.PlannedId, input)
            {
                Source = source,
                PreviewTicket = ticket,
                ApprovalToken = approvalToken,
                RequestId = "commit-run"
            });
    }

    [Test]
    public async Task PreviewCapturesStableDiffsBeforeAndProposedValuesThenRollsBack()
    {
        var h = new Harness();
        var result = h.Preview(h.Input());

        await Assert.That(result.Status).IsEqualTo(OperationExecutionStatus.Previewed);
        await Assert.That(result.PreviewTicket).IsNotNull();
        await Assert.That(result.ChangeSet).IsNotNull();
        await Assert.That(result.ChangeSet!.ChangedCount).IsEqualTo(2);
        await Assert.That(result.ChangeSet.SkippedCount).IsEqualTo(0);
        await Assert.That(result.ChangeSet.AddedCount).IsEqualTo(0);
        await Assert.That(result.ChangeSet.DeletedCount).IsEqualTo(0);
        await Assert.That(result.ChangeSet.HasIncompleteCoverage).IsTrue();
        await Assert.That(result.ChangeSet.Changes.Any(change => change.StableId == "uid-1"
            && change.Before == "old-secret" && change.Proposed == "new-secret"
            && change.Kind == OperationChangeKind.Changed)).IsTrue();
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");
        await Assert.That(h.Runtime.Targets[3].Value).IsEqualTo("old-3");
        await Assert.That(result.Committed).IsFalse();
        await Assert.That(result.RolledBack).IsTrue();
    }

    [Test]
    public async Task ReviewedCommitWithFreshTicketUpdatesTargetsAndVerifies()
    {
        var h = new Harness();
        var input = h.Input();
        var preview = h.Preview(input);
        var commit = h.Commit(input, preview.PreviewTicket);

        await Assert.That(commit.Status).IsEqualTo(OperationExecutionStatus.Succeeded);
        await Assert.That(commit.Committed).IsTrue();
        await Assert.That(commit.Verification?.Status).IsEqualTo(OperationVerification.PassedStatus);
        await Assert.That(commit.ChangeSet?.ChangedCount).IsEqualTo(2);
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("new-secret");
        await Assert.That(h.Runtime.Targets[2].Value).IsEqualTo("new-secret");
        await Assert.That(h.Runtime.Targets[3].Value).IsEqualTo("new-secret");
    }

    [Test]
    public async Task InterveningValueEditMakesPreviewStaleAndDoesNotWrite()
    {
        var h = new Harness();
        var input = h.Input();
        var preview = h.Preview(input);
        h.Runtime.Targets[3].Value = "edited-elsewhere";
        var commit = h.Commit(input, preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        await Assert.That(commit.Executed).IsFalse();
        await Assert.That(commit.Committed).IsFalse();
        await Assert.That(commit.Error?.Details is IReadOnlyList<OperationStaleTarget>).IsTrue();
        var mismatches = (IReadOnlyList<OperationStaleTarget>)commit.Error!.Details!;
        await Assert.That(mismatches.Any(item => item.StableId == "uid-3" && item.Reason == "value_changed")).IsTrue();
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");
        await Assert.That(h.Runtime.Targets[3].Value).IsEqualTo("edited-elsewhere");
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(1);
    }

    [Test]
    public async Task DeletedTargetMakesPreviewStale()
    {
        var h = new Harness();
        var input = h.Input();
        var preview = h.Preview(input);
        h.Runtime.Targets.Remove(1);
        var commit = h.Commit(input, preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        var mismatches = (IReadOnlyList<OperationStaleTarget>)commit.Error!.Details!;
        await Assert.That(mismatches.Any(item => item.StableId == "uid-1" && item.Reason == "element_deleted")).IsTrue();
        await Assert.That(h.Runtime.Targets.ContainsKey(1)).IsFalse();
        await Assert.That(h.Runtime.Targets[3].Value).IsEqualTo("old-3");
    }

    [Test]
    public async Task DocumentSwitchAndBindingChangeMakeTicketStale()
    {
        var h = new Harness();
        var input = h.Input();
        var preview = h.Preview(input);
        h.Runtime.DocumentKey = "C:\\models\\scenario-b.rvt";
        var switched = h.Commit(input, preview.PreviewTicket);
        h.Runtime.DocumentKey = "C:\\models\\scenario-a.rvt";
        var changedInput = h.Commit(h.Input("another"), preview.PreviewTicket);

        await Assert.That(switched.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        await Assert.That(changedInput.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");
    }

    [Test]
    public async Task ExpiredTicketRequiresAFreshPreview()
    {
        var h = new Harness();
        var input = h.Input();
        var preview = h.Preview(input);
        h.Now = h.Now.AddMinutes(6);
        var commit = h.Commit(input, preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        var mismatches = (IReadOnlyList<OperationStaleTarget>)commit.Error!.Details!;
        await Assert.That(mismatches[0].Reason).IsEqualTo("preview_expired");
    }

    [Test]
    public async Task PreflightAbortRefusesPinnedTargetBeforeTransaction()
    {
        var h = new Harness();
        h.Runtime.Targets[2].Pinned = true;
        var result = h.Commit(h.Input());

        await Assert.That(result.Error?.Code).IsEqualTo(OperationErrorCodes.PreflightBlocked);
        await Assert.That(result.Executed).IsFalse();
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(0);
        await Assert.That(result.PreflightReport?.BlockedCount).IsEqualTo(1);
        await Assert.That(result.PreflightReport!.Targets.Single(target => target.IsBlocked).Issues[0].Code).IsEqualTo("element_pinned");
        await Assert.That(h.Runtime.Targets[2].Pinned).IsTrue(); // never silently unpinned
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");
    }

    [Test]
    public async Task PreflightSkipWritesAllowedTargetsAndReportsPinnedTarget()
    {
        var h = new Harness();
        h.Runtime.Targets[2].Pinned = true;
        var input = h.Input(policy: "skip");
        var preview = h.Preview(input);
        var commit = h.Commit(input, preview.PreviewTicket);

        await Assert.That(commit.Committed).IsTrue();
        await Assert.That(commit.ChangeSet?.ChangedCount).IsEqualTo(2);
        await Assert.That(commit.ChangeSet?.SkippedCount).IsEqualTo(1);
        await Assert.That(commit.ChangeSet!.Changes.Single(change => change.Kind == OperationChangeKind.Skipped).Reason).IsEqualTo("element_pinned");
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("new-secret");
        await Assert.That(h.Runtime.Targets[2].Value).IsEqualTo("new-secret");
        await Assert.That(h.Runtime.Targets[2].Pinned).IsTrue();
    }

    [Test]
    public async Task PreflightReviewRequiresPreviewTicketAndStillExcludesBlockedTargets()
    {
        var h = new Harness();
        h.Runtime.Targets[2].BlockedReason = "not_owned";
        var input = h.Input(policy: "review");
        var direct = h.Commit(input);

        await Assert.That(direct.Error?.Code).IsEqualTo(OperationErrorCodes.PreflightReviewRequired);
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(0);
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");

        var preview = h.Preview(input);
        await Assert.That(preview.Status).IsEqualTo(OperationExecutionStatus.Previewed);
        await Assert.That(preview.PreflightReport?.BlockedCount).IsEqualTo(1);
        await Assert.That(preview.ChangeSet?.SkippedCount).IsEqualTo(1);
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");

        var commit = h.Commit(input, preview.PreviewTicket);
        await Assert.That(commit.Committed).IsTrue();
        await Assert.That(h.Runtime.Targets[2].Value).IsEqualTo("new-secret");
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("new-secret");
    }

    [Test]
    public async Task OwnershipChangeAfterReviewMakesPreflightFingerprintStale()
    {
        var h = new Harness();
        var input = h.Input(policy: "review");
        var preview = h.Preview(input);
        h.Runtime.Targets[1].BlockedReason = "not_owned";
        var commit = h.Commit(input, preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        var mismatches = (IReadOnlyList<OperationStaleTarget>)commit.Error!.Details!;
        await Assert.That(mismatches[0].Reason).IsEqualTo("preflight_changed");
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");
    }

    [Test]
    public async Task TransactionFailureAfterPreflightReportsActualRolledBackOutcome()
    {
        var h = new Harness();
        h.Runtime.CommitSucceeds = false;
        var input = h.Input();
        var preview = h.Preview(input);
        var commit = h.Commit(input, preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.CommitFailed);
        await Assert.That(commit.Committed).IsFalse();
        await Assert.That(commit.RolledBack).IsTrue();
        await Assert.That(commit.Executed).IsTrue();
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("old-secret");
        await Assert.That(commit.ChangeSet?.ChangedCount).IsEqualTo(2);
        var last = h.Runtime.History.Last();
        await Assert.That(last.Outcome).IsEqualTo(OperationHistoryOutcomes.RolledBack);
        await Assert.That(last.Committed).IsFalse();
        await Assert.That(last.RolledBack).IsTrue();
        await Assert.That(last.ChangedCount).IsEqualTo(2);
    }

    [Test]
    public async Task ExcludingAChangedTargetRecomputesPreviewWithFewerChanges()
    {
        var h = new Harness();
        var registration = h.Registry.Snapshot().Single();
        var operation = new PlannedSetOperation();
        var input = h.Input();
        var first = h.Preview(input);
        var excludedIds = first.ChangeSet!.Changes.Where(change => change.StableId == "uid-1").Select(change => change.StableId).ToList();
        var reduced = operation.WithExcludedTargets(input, excludedIds);
        var second = h.Preview(reduced);

        await Assert.That(first.ChangeSet.ChangedCount).IsEqualTo(2);
        await Assert.That(second.ChangeSet?.ChangedCount).IsEqualTo(1);
        await Assert.That(second.ChangeSet!.Changes.Any(change => change.StableId == "uid-1")).IsFalse();
        await Assert.That(registration.SupportsExclusions).IsTrue();
        await Assert.That(reduced.ExcludedUniqueIds).Contains("uid-1");
    }

    [Test]
    public async Task McpStrictApprovalCarriesPreviewTicketAndRejectsReplay()
    {
        var h = new Harness(expose: true);
        var input = h.Input();
        var preview = h.Preview(input, OperationInvocationSource.Mcp);
        await Assert.That(preview.ApprovalToken).IsNotNull();
        await Assert.That(preview.PreviewTicket).IsNotNull();

        var commit = h.Commit(input, source: OperationInvocationSource.Mcp, approvalToken: preview.ApprovalToken);
        await Assert.That(commit.Committed).IsTrue();
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("new-secret");

        var replay = h.Commit(input, source: OperationInvocationSource.Mcp, approvalToken: preview.ApprovalToken);
        await Assert.That(replay.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalMismatch);
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("new-secret");
    }

    [Test]
    public async Task McpApprovalTokenForStalePreviewIsRejectedAndConsumed()
    {
        var h = new Harness(expose: true);
        var input = h.Input();
        var preview = h.Preview(input, OperationInvocationSource.Mcp);
        h.Runtime.Targets[1].Value = "edited";
        var commit = h.Commit(input, source: OperationInvocationSource.Mcp, approvalToken: preview.ApprovalToken);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        await Assert.That(h.Runtime.Targets[1].Value).IsEqualTo("edited");
        await Assert.That(h.Runtime.Targets[3].Value).IsEqualTo("old-3");
        await Assert.That(h.Approvals.Count).IsEqualTo(0);
    }
}
