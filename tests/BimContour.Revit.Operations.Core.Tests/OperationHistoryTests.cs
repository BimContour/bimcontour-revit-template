using System.Text.Json;
using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations.Core.Tests;

public sealed class OperationHistoryTests
{
    private static string TempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bimcontour-history-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    [Test]
    public async Task DefaultHistoryNeverStoresSecretsRawModelValuesOrDocumentPaths()
    {
        var directory = TempDirectory();
        try
        {
            var clock = new DateTime(2027, 1, 2, 4, 0, 0, DateTimeKind.Utc);
            var history = new OperationHistoryFile(directory, clock: () => clock);
            var runtime = new ScenarioRuntime { DocumentKey = "C:\\clients\\secret-project\\model.rvt" };
            runtime.Targets[1] = new ScenarioTarget { Id = 1, UniqueId = "uid-1", Value = "before-raw-value" };
            runtime.Targets[2] = new ScenarioTarget { Id = 2, UniqueId = "uid-2", Value = "TOPSECRET-TOKEN" };
            var registry = new OperationRegistry();
            registry.Register("tests", new[] { PlannedSetOperation.Register() });
            var dispatcher = new OperationDispatcher(registry, new HistoryRuntimeBridge(runtime, history), clock: () => clock);
            var input = new PlannedInput { ElementIds = new long[] { 1, 2 }, Value = "proposed-very-secret" };

            var preview = dispatcher.Execute(new OperationRequest(PlannedSetOperation.PlannedId, input)
            {
                Source = OperationInvocationSource.Ribbon,
                Preview = true,
                RequestId = "preview-sensitive"
            });
            var commit = dispatcher.Execute(new OperationRequest(PlannedSetOperation.PlannedId, input)
            {
                Source = OperationInvocationSource.Ribbon,
                PreviewTicket = preview.PreviewTicket,
                RequestId = "commit-sensitive"
            });

            await Assert.That(commit.Committed).IsTrue();
            var raw = File.ReadAllText(Directory.GetFiles(directory, "operations-*.jsonl").Single());
            await Assert.That(raw).DoesNotContain("before-raw-value");
            await Assert.That(raw).DoesNotContain("proposed-very-secret");
            await Assert.That(raw).DoesNotContain("TOPSECRET-TOKEN");
            await Assert.That(raw).DoesNotContain("secret-project");
            await Assert.That(raw).DoesNotContain("scenario-a.rvt");

            var entries = history.ReadRecent();
            await Assert.That(entries.Count).IsEqualTo(2);
            await Assert.That(entries[0].Id).IsEqualTo("commit-sensitive");
            await Assert.That(entries[0].Outcome).IsEqualTo(OperationHistoryOutcomes.Committed);
            await Assert.That(entries[0].ChangedCount).IsEqualTo(2);
            await Assert.That(entries[0].CountsKnown).IsTrue();
            await Assert.That(entries[0].VerificationStatus).IsEqualTo(OperationVerification.PassedStatus);
            await Assert.That(entries[0].OperationId).IsEqualTo("tests.planned_set");
            await Assert.That(entries[0].Source).IsEqualTo("ribbon");
            await Assert.That(entries[0].DocumentHash).StartsWith("sha256:");
            await Assert.That(entries[0].InputHash).StartsWith("sha256:");
            await Assert.That(entries[1].Id).IsEqualTo("preview-sensitive");
            await Assert.That(entries[1].Outcome).IsEqualTo(OperationHistoryOutcomes.Previewed);
            await Assert.That(entries[1].Preview).IsTrue();
            await Assert.That(entries[1].PreviewId).IsNotNull();
            var serialized = JsonSerializer.Serialize(entries[0], OperationJson.Options);
            await Assert.That(serialized).DoesNotContain("old-secret");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public async Task HistoryFileRetainsConfiguredDaysAndIgnoresCorruptLines()
    {
        var directory = TempDirectory();
        try
        {
            var now = new DateTime(2027, 1, 10, 12, 0, 0, DateTimeKind.Utc);
            var history = new OperationHistoryFile(directory, retentionDays: 2, clock: () => now);
            File.WriteAllText(Path.Combine(directory, "operations-2027-01-01.jsonl"), "{\"old\":true}\n");
            await Assert.That(history.TryAppend(OperationHistoryEntry.UnknownOutcome(
                OperationId.Parse("tests.unknown"), OperationInvocationSource.Mcp, now, "run-1", 500))).IsTrue();
            File.AppendAllText(Path.Combine(directory, "operations-2027-01-10.jsonl"), "not-json\n");

            await Assert.That(File.Exists(Path.Combine(directory, "operations-2027-01-01.jsonl"))).IsFalse();
            var entries = history.ReadRecent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Outcome).IsEqualTo(OperationHistoryOutcomes.Unknown);
            await Assert.That(entries[0].ErrorCode).IsEqualTo("outcome_unknown");
            await Assert.That(entries[0].Executed).IsTrue();
            await Assert.That(history.RetentionDays).IsEqualTo(2);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Test]
    public async Task FailedAuditOrHistoryNeverChangesOperationResult()
    {
        var registry = new OperationRegistry();
        var runtime = new FailingHistoryRuntime();
        runtime.Targets[1] = new ScenarioTarget { Id = 1, UniqueId = "uid-1", Value = "old" };
        registry.Register("tests", new[] { PlannedSetOperation.Register() });
        var dispatcher = new OperationDispatcher(registry, runtime);
        var result = dispatcher.Execute(new OperationRequest(PlannedSetOperation.PlannedId,
            new PlannedInput { ElementIds = new long[] { 1 }, Value = "new" }));

        await Assert.That(result.Committed).IsTrue();
        await Assert.That(runtime.Targets[1].Value).IsEqualTo("new");
    }

    [Test]
    public async Task HistoryDistinguishesVerifiedFailurePartialCommitAndUnknown()
    {
        var id = OperationId.Parse("tests.history_classify");
        var verifyFailed = new OperationExecutionResult(id)
        {
            Status = OperationExecutionStatus.Failed,
            Executed = true,
            Committed = true,
            Verification = OperationVerification.Fail("post-commit value mismatch")
        };
        var partial = new OperationExecutionResult(id)
        {
            Status = OperationExecutionStatus.Succeeded,
            Executed = true,
            Committed = true,
            PartiallyCommitted = true
        };
        var unknown = OperationHistoryEntry.UnknownOutcome(id, OperationInvocationSource.Mcp,
            new DateTime(2027, 1, 2, 5, 0, 0, DateTimeKind.Utc), "unknown-run", 1234);

        await Assert.That(OperationHistoryEntry.Classify(verifyFailed)).IsEqualTo(OperationHistoryOutcomes.VerificationFailed);
        await Assert.That(OperationHistoryEntry.Classify(partial)).IsEqualTo(OperationHistoryOutcomes.PartiallyCommitted);
        await Assert.That(unknown.Outcome).IsEqualTo(OperationHistoryOutcomes.Unknown);
        await Assert.That(unknown.ErrorCode).IsEqualTo("outcome_unknown");
        await Assert.That(unknown.Executed).IsTrue();
        await Assert.That(unknown.Committed).IsFalse();
    }

    [Test]
    public async Task ChangeSetExportEscapesCsvAndIncludesBeforeProposedAndCountsInJson()
    {
        var set = new OperationChangeSet
        {
            Coverage = OperationChangeCoverage.Partial,
            Limitations = { "Geometry is not covered." },
            Changes =
            {
                new OperationChange
                {
                    Kind = OperationChangeKind.Changed, StableId = "uid,1", DisplayId = "10",
                    TargetType = "text_parameter", TargetName = "Comments", Before = "old \"value\"",
                    Proposed = "line1\nline2"
                },
                new OperationChange
                {
                    Kind = OperationChangeKind.Skipped, StableId = "uid-2", DisplayId = "20",
                    TargetType = "text_parameter", TargetName = "Mark", Reason = "element_pinned"
                },
                new OperationChange
                {
                    Kind = OperationChangeKind.Added, StableId = "uid-3", DisplayId = "30",
                    TargetType = "element", TargetName = "New wall"
                },
                new OperationChange
                {
                    Kind = OperationChangeKind.Deleted, StableId = "uid-4", DisplayId = "40",
                    TargetType = "element", TargetName = "Old wall"
                }
            }
        };

        var csv = OperationChangeSetExporter.ToCsv(set);
        var json = OperationChangeSetExporter.ToJson(set);

        await Assert.That(csv).Contains("\"uid,1\"");
        await Assert.That(csv).Contains("\"old \"\"value\"\"\"");
        await Assert.That(csv).Contains("\"line1\nline2\"");
        await Assert.That(csv).Contains("skipped");
        await Assert.That(csv).Contains("added");
        await Assert.That(csv).Contains("deleted");
        await Assert.That(json).Contains("\"changedCount\":1");
        await Assert.That(json).Contains("\"addedCount\":1");
        await Assert.That(json).Contains("\"deletedCount\":1");
        await Assert.That(json).Contains("\"skippedCount\":1");
        await Assert.That(json).Contains("\"coverage\":\"partial\"");
    }

    private sealed class HistoryRuntimeBridge : IOperationRuntime, IOperationHistoryRuntime
    {
        private readonly ScenarioRuntime _inner;
        private readonly OperationHistoryFile _history;
        public HistoryRuntimeBridge(ScenarioRuntime inner, OperationHistoryFile history)
        {
            _inner = inner;
            _history = history;
        }
        public OperationDocumentInfo GetActiveDocument() => _inner.GetActiveDocument();
        public IOperationTransaction BeginTransaction(OperationMetadata metadata, bool preview) => _inner.BeginTransaction(metadata, preview);
        public object? CreateNativeContext(OperationCallContext context) => _inner.CreateNativeContext(context);
        public void WriteAudit(OperationAuditRecord record) => _inner.WriteAudit(record);
        public void WriteHistory(OperationHistoryEntry entry) => _history.TryAppend(entry);
    }

    private sealed class FailingHistoryRuntime : IOperationRuntime, IOperationHistoryRuntime
    {
        private readonly ScenarioRuntime _inner = new();
        public Dictionary<long, ScenarioTarget> Targets => _inner.Targets;
        public OperationDocumentInfo GetActiveDocument() => _inner.GetActiveDocument();
        public IOperationTransaction BeginTransaction(OperationMetadata metadata, bool preview) => _inner.BeginTransaction(metadata, preview);
        public object? CreateNativeContext(OperationCallContext context) => _inner.CreateNativeContext(context);
        public void WriteAudit(OperationAuditRecord record) => throw new IOException("audit failed");
        public void WriteHistory(OperationHistoryEntry entry) => throw new IOException("history failed");
    }
}
