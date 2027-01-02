using Autodesk.Revit.DB;
using BimContour.Revit.Mcp.Utils;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.ParameterChecker;
using BimContour.Revit.ParameterChecker.Core;
using BimContour.Revit.Sample.Tests.Fixtures;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.Sample.Tests;

/// <summary>
///     Revit-hosted end-to-end coverage for parameter diffs, preflight, stale preview rejection,
///     rollback and two-document MCP approval. Requires a running Revit test host
///     (<c>make test-revit REVIT=24</c>); the Revit-free suite exercises the same policies with fakes.
/// </summary>
public sealed class OperationModelChangeTests : RevitApiTest
{
    private TemporaryRevitDocument _fixture = null!;
    private RevitElementBuilder _builder = null!;
    private Level _level = null!;
    private Wall _wallA = null!;
    private Wall _wallB = null!;
    private string _historyDirectory = null!;
    private OperationHistoryFile _history = null!;
    private OperationRegistry _registry = null!;
    private OperationApprovalStore _approvals = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _fixture = new TemporaryRevitDocument(Application);
        _builder = new RevitElementBuilder(_fixture.Document);
        _fixture.Run("Seed operation fixture", document =>
        {
            _level = _builder.AddLevel(0, "Fixture level");
            _wallA = _builder.AddWall(_level, 0, 0, 5, 0, "initial-a");
            _wallB = _builder.AddWall(_level, 0, 2, 5, 2, "initial-b");
        });
        _historyDirectory = Path.Combine(Path.GetTempPath(), "bimcontour-live-" + Guid.NewGuid().ToString("N"));
        _history = new OperationHistoryFile(_historyDirectory);
        _registry = new OperationRegistry();
        _registry.Register("live-tests", new[]
        {
            RevitOperationRegistration.Create(
                new SetTextParameterOperation(false),
                new OperationRegistrationOptions { ExposeToMcp = true })
        });
        _approvals = new OperationApprovalStore();
    }

    [After(Test)]
    public void Cleanup()
    {
        _fixture?.Dispose();
        try
        {
            if (!string.IsNullOrEmpty(_historyDirectory) && Directory.Exists(_historyDirectory))
                Directory.Delete(_historyDirectory, true);
        }
        catch
        {
            // Temporary history cleanup must not hide the test result.
        }
    }

    private OperationDispatcher Dispatcher(Document? document = null, OperationApprovalStore? approvals = null)
        => new(_registry, new RevitOperationRuntime(document ?? _fixture.Document, audit: null, history: _history), approvals ?? _approvals);

    private static long Id(Element element) => element.Id.GetValue();

    private SetTextParameterInput Input(string value, string policy = "abort") => new()
    {
        ElementIds = new[] { Id(_wallA), Id(_wallB) },
        ParameterName = RevitElementBuilder.CommentsParameter,
        Value = value,
        ConflictPolicy = policy
    };

    private OperationExecutionResult Execute(OperationDispatcher dispatcher, SetTextParameterInput input, bool preview = false,
        OperationPreviewTicket? ticket = null, OperationInvocationSource source = OperationInvocationSource.Test,
        string? approvalToken = null)
        => dispatcher.Execute(new OperationRequest(SetTextParameterOperation.StableId, input)
        {
            Source = source,
            Preview = preview,
            PreviewTicket = ticket,
            ApprovalToken = approvalToken,
            RequestId = "live-" + Guid.NewGuid().ToString("N").Substring(0, 8)
        });

    [Test]
    public async Task PreviewCapturesDiffRollsBackAndReviewedCommitVerifies()
    {
        var input = Input("proposed");
        var preview = Execute(Dispatcher(), input, preview: true);

        await Assert.That(preview.Status).IsEqualTo(OperationExecutionStatus.Previewed);
        await Assert.That(preview.ChangeSet?.ChangedCount).IsEqualTo(2);
        await Assert.That(preview.ChangeSet!.Changes.Any(change => change.StableId == _wallA.UniqueId
            && change.Before == "initial-a" && change.Proposed == "proposed")).IsTrue();
        await Assert.That(preview.ChangeSet.HasIncompleteCoverage).IsTrue();
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "initial-a");
        RevitAssertions.ParameterEquals(_fixture.Document, _wallB.Id, "Comments", "initial-b");

        var commit = Execute(Dispatcher(), input, ticket: preview.PreviewTicket);

        await Assert.That(commit.Committed).IsTrue();
        await Assert.That(commit.Verification?.Status).IsEqualTo(OperationVerification.PassedStatus);
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "proposed");
        RevitAssertions.ParameterEquals(_fixture.Document, _wallB.Id, "Comments", "proposed");
        var history = _history.ReadRecent();
        await Assert.That(history.Any(entry => entry.Outcome == OperationHistoryOutcomes.Previewed
            && entry.ChangedCount == 2)).IsTrue();
        await Assert.That(history.Any(entry => entry.Outcome == OperationHistoryOutcomes.Committed
            && entry.VerificationStatus == OperationVerification.PassedStatus)).IsTrue();
    }

    [Test]
    public async Task InterveningEditAfterPreviewIsRejectedAsStaleWithoutWriting()
    {
        var input = Input("proposed");
        var preview = Execute(Dispatcher(), input, preview: true);
        _fixture.Run("Intervening edit", _ =>
            RevitElementBuilder.SetText(_wallB, "Comments", "edited-elsewhere"));

        var commit = Execute(Dispatcher(), input, ticket: preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        await Assert.That(commit.Committed).IsFalse();
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "initial-a");
        RevitAssertions.ParameterEquals(_fixture.Document, _wallB.Id, "Comments", "edited-elsewhere");
    }

    [Test]
    public async Task DeletedTargetAfterPreviewIsRejectedAsStale()
    {
        var input = Input("proposed");
        var preview = Execute(Dispatcher(), input, preview: true);
        _fixture.Run("Delete target", document => document.Delete(_wallB.Id));

        var commit = Execute(Dispatcher(), input, ticket: preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        RevitAssertions.ElementMissing(_fixture.Document, _wallB.Id);
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "initial-a");
    }

    [Test]
    public async Task TicketFromAnotherDocumentIsRejectedBeforeWriting()
    {
        var input = Input("proposed");
        var preview = Execute(Dispatcher(), input, preview: true);
        using var second = new TemporaryRevitDocument(Application);
        var commit = Execute(Dispatcher(second.Document), input, ticket: preview.PreviewTicket);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.StalePreview);
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "initial-a");
    }

    [Test]
    public async Task PinnedTargetAbortsByDefaultAndIsNeverUnpinned()
    {
        _fixture.Run("Pin wall", _ => RevitElementBuilder.Pin(_wallB));
        var result = Execute(Dispatcher(), Input("proposed"));

        await Assert.That(result.Error?.Code).IsEqualTo(OperationErrorCodes.PreflightBlocked);
        await Assert.That(result.PreflightReport?.Targets.Single(target => target.IsBlocked).Issues[0].Code).IsEqualTo("element_pinned");
        await Assert.That(_wallB.Pinned).IsTrue();
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "initial-a");
        RevitAssertions.ParameterEquals(_fixture.Document, _wallB.Id, "Comments", "initial-b");
    }

    [Test]
    public async Task PinnedTargetCanBeSkippedOrExplicitlyReviewed()
    {
        _fixture.Run("Pin wall", _ => RevitElementBuilder.Pin(_wallB));
        var skip = Execute(Dispatcher(), Input("skip-value", "skip"));
        await Assert.That(skip.Committed).IsTrue();
        await Assert.That(skip.ChangeSet?.SkippedCount).IsEqualTo(1);
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "skip-value");
        RevitAssertions.ParameterEquals(_fixture.Document, _wallB.Id, "Comments", "initial-b");
        await Assert.That(_wallB.Pinned).IsTrue();

        var reviewInput = Input("review-value", "review");
        var direct = Execute(Dispatcher(), reviewInput);
        await Assert.That(direct.Error?.Code).IsEqualTo(OperationErrorCodes.PreflightReviewRequired);
        var preview = Execute(Dispatcher(), reviewInput, preview: true);
        await Assert.That(preview.Status).IsEqualTo(OperationExecutionStatus.Previewed);
        await Assert.That(preview.ChangeSet?.SkippedCount).IsEqualTo(1);
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "skip-value");
        var commit = Execute(Dispatcher(), reviewInput, ticket: preview.PreviewTicket);
        await Assert.That(commit.Committed).IsTrue();
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "review-value");
        RevitAssertions.ParameterEquals(_fixture.Document, _wallB.Id, "Comments", "initial-b");
        await Assert.That(_wallB.Pinned).IsTrue();
    }

    [Test]
    public async Task TransactionFailureAfterPreflightRollsBackAndHistoryReportsRolledBack()
    {
        var registry = new OperationRegistry();
        registry.Register("throwing", new[] { RevitOperationRegistration.Create(new ThrowingAfterPreflightOperation(_wallA)) });
        var dispatcher = new OperationDispatcher(registry,
            new RevitOperationRuntime(_fixture.Document, audit: null, history: _history));
        var result = dispatcher.Execute(new OperationRequest(ThrowingAfterPreflightOperation.Id, NoOperationInput.Instance)
        {
            Source = OperationInvocationSource.Ribbon,
            RequestId = "throwing-live"
        });

        await Assert.That(result.Error?.Code).IsEqualTo("simulated_failure");
        await Assert.That(result.Executed).IsTrue();
        await Assert.That(result.RolledBack).IsTrue();
        await Assert.That(result.Committed).IsFalse();
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "initial-a");
        var entry = _history.ReadRecent().First(item => item.Id == "throwing-live");
        await Assert.That(entry.Outcome).IsEqualTo(OperationHistoryOutcomes.RolledBack);
        await Assert.That(entry.Committed).IsFalse();
        await Assert.That(entry.RolledBack).IsTrue();
    }

    [Test]
    public async Task McpApprovalFromOneDocumentCannotBeConsumedInAnother()
    {
        var input = Input("mcp-value");
        var preview = Execute(Dispatcher(), input, preview: true, source: OperationInvocationSource.Mcp);
        await Assert.That(preview.ApprovalToken).IsNotNull();

        using var second = new TemporaryRevitDocument(Application);
        var wrongDocument = Execute(Dispatcher(second.Document), input, source: OperationInvocationSource.Mcp,
            approvalToken: preview.ApprovalToken);
        await Assert.That(wrongDocument.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalMismatch);
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "initial-a");

        var approved = Execute(Dispatcher(), input, source: OperationInvocationSource.Mcp, approvalToken: preview.ApprovalToken);
        await Assert.That(approved.Committed).IsTrue();
        RevitAssertions.ParameterEquals(_fixture.Document, _wallA.Id, "Comments", "mcp-value");
        RevitAssertions.ParameterEquals(_fixture.Document, _wallB.Id, "Comments", "mcp-value");
    }

    private sealed class ThrowingAfterPreflightOperation : IRevitOperation<NoOperationInput, string>, IRevitPreflightOperation<NoOperationInput>
    {
        public static readonly OperationId Id = OperationId.Parse("tests.throwing_after_preflight");
        private readonly Wall _wall;
        private static readonly OperationMetadata OperationMetadata = new(Id, "Throwing test", "Changes a parameter then fails.", OperationKind.ModelWrite);
        public ThrowingAfterPreflightOperation(Wall wall) => _wall = wall;
        public OperationMetadata Metadata => OperationMetadata;
        public OperationValidationResult Validate(NoOperationInput input, OperationValidationContext context) => OperationValidationResult.Success;
        public OperationPreflightReport Inspect(NoOperationInput input, RevitOperationContext context)
            => new() { Policy = OperationPreflightPolicies.Abort, Targets = new List<OperationPreflightTarget>() };
        public string Execute(NoOperationInput input, RevitOperationContext context)
        {
            _wall.LookupParameter("Comments")!.Set("must-roll-back");
            throw new OperationException("simulated_failure", "Simulated failure after a preflight-approved change.");
        }
    }
}
