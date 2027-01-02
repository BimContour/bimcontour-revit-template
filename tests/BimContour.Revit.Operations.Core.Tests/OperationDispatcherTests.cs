using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations.Core.Tests;

public sealed class OperationDispatcherTests
{
    private static (OperationRegistry Registry, FakeRuntime Runtime, OperationDispatcher Dispatcher) Create(
        bool exposedWrite = true,
        bool failAfterWrite = false,
        Action<OperationCallContext>? onExecute = null,
        Func<OperationCallContext, OperationVerification>? verify = null)
    {
        var registry = new OperationRegistry();
        var runtime = new FakeRuntime();
        registry.Register("tests", new[]
        {
            TestOperations.Echo(exposed: true),
            TestOperations.Write(runtime, exposedWrite, failAfterWrite, onExecute, verify)
        });
        return (registry, runtime, new OperationDispatcher(registry, runtime));
    }

    private static SetTextInput Input(string value = "updated")
        => new() { ElementIds = new long[] { 1, 2 }, Value = value };

    [Test]
    public async Task ReadOnlyOperationReturnsTypedResultWithoutTransactionAndAudits()
    {
        var (_, runtime, dispatcher) = Create();
        var result = new OperationExecutionResult<string>(
            dispatcher.Execute(new OperationRequest(TestOperations.EchoId, new SetTextInput { Value = "ok" })
            {
                Source = OperationInvocationSource.Ribbon,
                RequestId = "req-1"
            }));

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Result).IsEqualTo("ok");
        await Assert.That(result.Executed).IsTrue();
        await Assert.That(result.Committed).IsFalse();
        await Assert.That(runtime.BeginCount).IsEqualTo(0);
        await Assert.That(runtime.Audit.Count).IsEqualTo(1);
        await Assert.That(runtime.Audit[0].IsReadOnly).IsTrue();
        await Assert.That(runtime.Audit[0].Ok).IsTrue();
        await Assert.That(runtime.Audit[0].RequestId).IsEqualTo("req-1");
    }

    [Test]
    public async Task InvalidTypedArgumentsAreRefusedBeforeAnyTransaction()
    {
        var (_, runtime, dispatcher) = Create();
        var result = dispatcher.Execute(new OperationRequest(TestOperations.WriteId)
        {
            Source = OperationInvocationSource.Mcp,
            Input = new SetTextInput { ElementIds = Array.Empty<long>(), Value = "x" }
        });

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error?.Code).IsEqualTo(OperationErrorCodes.InvalidArguments);
        await Assert.That(result.Executed).IsFalse();
        await Assert.That(runtime.BeginCount).IsEqualTo(0);
        await Assert.That(result.Error?.Details as IReadOnlyList<OperationValidationIssue>).IsNotNull();
    }

    [Test]
    public async Task WriteCommitsInDispatcherTransactionAndVerifiesReadBack()
    {
        var (_, runtime, dispatcher) = Create();
        var result = new OperationExecutionResult<string>(
            dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
            {
                Source = OperationInvocationSource.Ribbon
            }));

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Result).IsEqualTo("updated");
        await Assert.That(result.Committed).IsTrue();
        await Assert.That(result.Executed).IsTrue();
        await Assert.That(result.RolledBack).IsFalse();
        await Assert.That(result.Verification?.Status).IsEqualTo(OperationVerification.PassedStatus);
        await Assert.That(runtime.Session.Value).IsEqualTo("updated");
        await Assert.That(runtime.Transactions.Single().CommitCalled).IsTrue();
        await Assert.That(runtime.Audit.Single().Verification?["status"]?.GetValue<string>())
            .IsEqualTo(OperationVerification.PassedStatus);
    }

    [Test]
    public async Task OperationFailureRollsBackAndReportsStableCode()
    {
        var (_, runtime, dispatcher) = Create(failAfterWrite: true);
        var result = dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
        {
            Source = OperationInvocationSource.Ribbon
        });

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error?.Code).IsEqualTo("sample_failure");
        await Assert.That(result.Executed).IsTrue();
        await Assert.That(result.Committed).IsFalse();
        await Assert.That(result.RolledBack).IsTrue();
        await Assert.That(runtime.Session.Value).IsEqualTo("initial");
        await Assert.That(runtime.Audit.Single().ErrorCode).IsEqualTo("sample_failure");
    }

    [Test]
    public async Task PreviewRollsBackWithoutCommitAndReportsRollbackKind()
    {
        var (_, runtime, dispatcher) = Create();
        var result = new OperationExecutionResult<string>(
            dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
            {
                Source = OperationInvocationSource.Test,
                Preview = true
            }));

        await Assert.That(result.Status).IsEqualTo(OperationExecutionStatus.Previewed);
        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.IsPreview).IsTrue();
        await Assert.That(result.PreviewKind).IsEqualTo("rollback");
        await Assert.That(result.Committed).IsFalse();
        await Assert.That(result.RolledBack).IsTrue();
        await Assert.That(result.Executed).IsTrue();
        await Assert.That(runtime.Session.Value).IsEqualTo("initial");
        await Assert.That(runtime.Transactions.Single().CommitCalled).IsFalse();
        await Assert.That(runtime.Transactions.Single().RolledBack).IsTrue();
        await Assert.That(result.ApprovalToken).IsNull();
    }

    [Test]
    public async Task CancellationBeforeExecutionDoesNotOpenATransaction()
    {
        var (_, runtime, dispatcher) = Create();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var result = dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
        {
            Source = OperationInvocationSource.Ribbon,
            Cancellation = cts.Token
        });

        await Assert.That(result.Status).IsEqualTo(OperationExecutionStatus.Cancelled);
        await Assert.That(result.Executed).IsFalse();
        await Assert.That(runtime.BeginCount).IsEqualTo(0);
        await Assert.That(runtime.Audit.Single().ErrorCode).IsEqualTo(OperationErrorCodes.Cancelled);
    }

    [Test]
    public async Task CancellationAtSafeBoundaryAfterBodyWorkRollsBackEverything()
    {
        CancellationTokenSource? cts = null;
        var (_, runtime, dispatcher) = Create(onExecute: context =>
        {
            context.Report("processing");
            cts!.Cancel();
        });
        cts = new CancellationTokenSource();
        var result = dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
        {
            Source = OperationInvocationSource.Ribbon,
            Cancellation = cts.Token
        });

        await Assert.That(result.Status).IsEqualTo(OperationExecutionStatus.Cancelled);
        await Assert.That(result.Executed).IsTrue();
        await Assert.That(result.Committed).IsFalse();
        await Assert.That(result.RolledBack).IsTrue();
        await Assert.That(runtime.Session.Value).IsEqualTo("initial");
        await Assert.That(runtime.Transactions.Single().CommitCalled).IsFalse();
    }

    [Test]
    public async Task RejectedCommitIsReportedAsFailedAndNotCommitted()
    {
        var (_, runtime, dispatcher) = Create();
        runtime.CommitSucceeds = false;
        var result = dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
        {
            Source = OperationInvocationSource.Ribbon
        });

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error?.Code).IsEqualTo(OperationErrorCodes.CommitFailed);
        await Assert.That(result.Committed).IsFalse();
        await Assert.That(result.RolledBack).IsTrue();
        await Assert.That(result.Error?.Message).Contains("ForcedFailure");
        await Assert.That(runtime.Session.Value).IsEqualTo("initial");
    }

    [Test]
    public async Task ReadBackFailureKeepsCommittedFlagAndReturnsVerifyFailed()
    {
        var (_, runtime, dispatcher) = Create(verify: _ => OperationVerification.Fail("value was not stored"));
        var result = dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
        {
            Source = OperationInvocationSource.Ribbon
        });

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error?.Code).IsEqualTo(OperationErrorCodes.VerifyFailed);
        await Assert.That(result.Committed).IsTrue();
        await Assert.That(result.Executed).IsTrue();
        await Assert.That(result.Verification?.IsFailed).IsTrue();
        await Assert.That(runtime.Session.Value).IsEqualTo("updated");
        await Assert.That(result.Error?.Message).Contains("WAS committed");
    }

    [Test]
    public async Task ReadOnlyDocumentAndMissingDocumentAreRefusedBeforeTransaction()
    {
        var (_, runtime, dispatcher) = Create();
        runtime.DocumentIsReadOnly = true;
        var readOnly = dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input()));

        runtime.DocumentIsReadOnly = false;
        runtime.HasDocument = false;
        var missing = new OperationExecutionResult<string>(
            dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())));

        await Assert.That(readOnly.Error?.Code).IsEqualTo(OperationErrorCodes.ReadOnlyDocument);
        await Assert.That(missing.Error?.Code).IsEqualTo(OperationErrorCodes.NoDocument);
        await Assert.That(runtime.BeginCount).IsEqualTo(0);
    }

    [Test]
    public async Task PermissionDeniedNeverStartsATransaction()
    {
        var (_, runtime, dispatcher) = Create();
        var result = dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())
        {
            Source = OperationInvocationSource.Mcp,
            AllowWrite = false
        });

        await Assert.That(result.Error?.Code).IsEqualTo(OperationErrorCodes.PermissionDenied);
        await Assert.That(runtime.BeginCount).IsEqualTo(0);
    }

    [Test]
    public async Task AuditFailureNeverChangesTheOperationOutcome()
    {
        var (_, runtime, dispatcher) = Create();
        runtime.FailAudit = true;
        var result = new OperationExecutionResult<string>(
            dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Input())));

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Committed).IsTrue();
        await Assert.That(runtime.Session.Value).IsEqualTo("updated");
    }
}
