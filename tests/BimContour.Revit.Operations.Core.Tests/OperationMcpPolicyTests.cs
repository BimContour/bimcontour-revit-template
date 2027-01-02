using System.Text.Json.Nodes;
using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations.Core.Tests;

public sealed class OperationMcpPolicyTests
{
    private sealed class Harness
    {
        public Harness(TimeSpan? ttl = null)
        {
            Registry = new OperationRegistry();
            Runtime = new FakeRuntime();
            Clock = () => Now;
            Approvals = new OperationApprovalStore(ttl ?? TimeSpan.FromMinutes(5), () => Now);
            Dispatcher = new OperationDispatcher(Registry, Runtime, Approvals, () => Now);
            Registry.Register("tests", new[]
            {
                TestOperations.Echo(exposed: true),
                TestOperations.Write(Runtime, exposed: true)
            });
        }

        public DateTime Now { get; set; } = new(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        public Func<DateTime> Clock { get; }
        public OperationRegistry Registry { get; }
        public FakeRuntime Runtime { get; }
        public OperationApprovalStore Approvals { get; }
        public OperationDispatcher Dispatcher { get; }

        public OperationExecutionResult Preview(object? input = null)
            => Dispatcher.Execute(new OperationRequest(TestOperations.WriteId, input ?? Input("updated"))
            {
                Source = OperationInvocationSource.Mcp,
                Preview = true,
                AllowWrite = true,
                RequestId = "preview"
            });

        public OperationExecutionResult Commit(string? token, object? input = null)
            => Dispatcher.Execute(new OperationRequest(TestOperations.WriteId, input ?? Input("updated"))
            {
                Source = OperationInvocationSource.Mcp,
                ApprovalToken = token,
                AllowWrite = true,
                RequestId = "commit"
            });

        public static SetTextInput Input(string value) => new() { ElementIds = new long[] { 1, 2 }, Value = value };
    }

    [Test]
    public async Task McpWriteWithoutPreviewIsRefusedAsApprovalRequired()
    {
        var h = new Harness();
        var result = h.Commit(null);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalRequired);
        await Assert.That(result.Executed).IsFalse();
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(0);
        await Assert.That(h.Runtime.Session.Value).IsEqualTo("initial");
        await Assert.That(h.Runtime.Audit.Last().Approval?["state"]?.GetValue<string>()).IsEqualTo("required");
    }

    [Test]
    public async Task PreviewIssuesSingleUseTokenThenCommitAppliesExactlyOnce()
    {
        var h = new Harness();
        var preview = h.Preview();

        await Assert.That(preview.Status).IsEqualTo(OperationExecutionStatus.Previewed);
        await Assert.That(preview.ApprovalToken).IsNotNull();
        await Assert.That(preview.ApprovalExpiresAt).IsNotNull();
        await Assert.That(h.Runtime.Session.Value).IsEqualTo("initial");
        await Assert.That(h.Approvals.Count).IsEqualTo(1);
        await Assert.That(h.Runtime.Audit.Last().Approval?["state"]?.GetValue<string>()).IsEqualTo("issued");

        var commit = h.Commit(preview.ApprovalToken);
        await Assert.That(commit.IsSuccess).IsTrue();
        await Assert.That(commit.Committed).IsTrue();
        await Assert.That(h.Runtime.Session.Value).IsEqualTo("updated");
        await Assert.That(h.Approvals.Count).IsEqualTo(0);
        await Assert.That(h.Runtime.Audit.Last().Approval?["state"]?.GetValue<string>()).IsEqualTo("consumed");
        await Assert.That(h.Runtime.Audit.Last().Input?.ToJsonString()).Contains("updated");
    }

    [Test]
    public async Task ReusedApprovalIsRejectedWithoutASecondWrite()
    {
        var h = new Harness();
        var preview = h.Preview();
        var first = h.Commit(preview.ApprovalToken);
        var second = h.Commit(preview.ApprovalToken);

        await Assert.That(first.Committed).IsTrue();
        await Assert.That(second.IsSuccess).IsFalse();
        await Assert.That(second.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalMismatch);
        await Assert.That(h.Runtime.Session.WriteCalls).IsEqualTo(2); // one preview body + one committed body
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(2);
    }

    [Test]
    public async Task ExpiredApprovalIsRejectedAfterTtl()
    {
        var h = new Harness(TimeSpan.FromSeconds(30));
        var preview = h.Preview();
        h.Now = h.Now.AddSeconds(31);
        var commit = h.Commit(preview.ApprovalToken);

        await Assert.That(commit.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalMismatch);
        await Assert.That(commit.Error?.Message).Contains("expired");
        await Assert.That(h.Runtime.Session.Value).IsEqualTo("initial");
        await Assert.That(h.Approvals.Count).IsEqualTo(0);
    }

    [Test]
    public async Task WrongDocumentApprovalIsRejectedAndDoesNotConsumeTheOriginalToken()
    {
        var h = new Harness();
        var preview = h.Preview();
        h.Runtime.DocumentKey = "model-b.rvt";
        var wrong = h.Commit(preview.ApprovalToken);

        await Assert.That(wrong.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalMismatch);
        await Assert.That(wrong.Executed).IsFalse();
        await Assert.That(h.Runtime.Session.Value).IsEqualTo("initial");
        await Assert.That(h.Approvals.Count).IsEqualTo(1);

        h.Runtime.DocumentKey = "model-a.rvt";
        var correct = h.Commit(preview.ApprovalToken);
        await Assert.That(correct.Committed).IsTrue();
        await Assert.That(h.Runtime.Session.Value).IsEqualTo("updated");
    }

    [Test]
    public async Task ChangedInputDoesNotConsumeApprovalForOriginalRequest()
    {
        var h = new Harness();
        var preview = h.Preview();
        var mismatched = h.Commit(preview.ApprovalToken, Harness.Input("other"));

        await Assert.That(mismatched.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalMismatch);
        await Assert.That(h.Approvals.Count).IsEqualTo(1);

        var original = h.Commit(preview.ApprovalToken);
        await Assert.That(original.Committed).IsTrue();
        await Assert.That(h.Runtime.Session.Value).IsEqualTo("updated");
    }

    [Test]
    public async Task ApprovalOnReadOnlyOrPreviewRequestIsUnsupported()
    {
        var h = new Harness();
        var readOnly = h.Dispatcher.Execute(new OperationRequest(TestOperations.EchoId, new SetTextInput { Value = "x" })
        {
            Source = OperationInvocationSource.Mcp,
            ApprovalToken = "opv_not-real"
        });
        var preview = h.Dispatcher.Execute(new OperationRequest(TestOperations.WriteId, Harness.Input("updated"))
        {
            Source = OperationInvocationSource.Mcp,
            Preview = true,
            ApprovalToken = "opv_not-real"
        });

        await Assert.That(readOnly.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalUnsupported);
        await Assert.That(preview.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalUnsupported);
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(0);
        await Assert.That(h.Approvals.Count).IsEqualTo(0);
        await Assert.That(h.Runtime.Audit.Last().Approval?["state"]?.GetValue<string>()).IsEqualTo("unsupported");
    }

    [Test]
    public async Task PrivateOperationCannotBeInvokedEvenWithApproval()
    {
        var h = new Harness();
        h.Registry.Register("tests", new[]
        {
            TestOperations.Echo(exposed: true),
            TestOperations.Write(h.Runtime, exposed: false)
        });
        var preview = h.Preview();

        await Assert.That(preview.Error?.Code).IsEqualTo(OperationErrorCodes.NotAvailable);
        await Assert.That(h.Approvals.Count).IsEqualTo(0);
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(0);
    }

    [Test]
    public async Task ReadOnlyMcpOperationRunsWithoutTransactionOrApproval()
    {
        var h = new Harness();
        var result = h.Dispatcher.Execute(new OperationRequest(TestOperations.EchoId, new SetTextInput { Value = "read" })
        {
            Source = OperationInvocationSource.Mcp,
            Preview = true
        });

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Data).IsEqualTo("read");
        await Assert.That(result.IsPreview).IsFalse();
        await Assert.That(result.ApprovalToken).IsNull();
        await Assert.That(h.Runtime.BeginCount).IsEqualTo(0);
        await Assert.That(result.Committed).IsFalse();
    }

    [Test]
    public async Task McpInputBindingCanonicalizesPropertyOrderForTheSamePreviewBinding()
    {
        var h = new Harness();
        var registration = h.Registry.Snapshot().Single(item => item.Metadata.Id == TestOperations.WriteId);
        var reverse = TestOperations.Json("{\"value\":\"updated\",\"elementIds\":[1,2]}");
        var validation = registration.Bind(reverse, out var raw, out _);
        await Assert.That(validation.IsValid).IsTrue();

        var preview = h.Preview(raw);
        var commit = h.Commit(preview.ApprovalToken, raw);
        await Assert.That(commit.Committed).IsTrue();
    }
}
