using Autodesk.Revit.DB;
using BimContour.Revit.Mcp;
using BimContour.Revit.Mcp.Utils;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Sample.Tests.Fixtures;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Limiters;

namespace BimContour.Revit.Sample.Tests;

/// <summary>
///     Revit-hosted coverage for the shared typed-operation dispatcher. The operation is a
///     test-only fixture: the template intentionally ships no feature plugin.
/// </summary>
[ParallelLimiter<RevitParallelLimit>]
public sealed class TemplateOperationTests : RevitApiUiTest
{
    private TemporaryRevitDocument _fixture = null!;
    private Wall _wall = null!;
    private string _historyDirectory = null!;
    private OperationHistoryFile _history = null!;
    private OperationRegistry _registry = null!;
    private OperationApprovalStore _approvals = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _fixture = new TemporaryRevitDocument(UiApplication.Application);
        var builder = new RevitElementBuilder(_fixture.Document);
        _fixture.Run("Seed operation fixture", _ =>
        {
            var level = builder.AddLevel(0, "Fixture level");
            _wall = builder.AddWall(level, 0, 0, 5, 0, "initial");
        });
        _historyDirectory = Path.Combine(Path.GetTempPath(), "bimcontour-live-" + Guid.NewGuid().ToString("N"));
        _history = new OperationHistoryFile(_historyDirectory);
        _registry = new OperationRegistry();
        _registry.Register("template-tests", new[]
        {
            RevitOperationRegistration.Create(
                new TemplateSetCommentOperation(),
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

    [Test]
    public async Task PreviewRollsBackAndApprovalCannotCrossDocuments()
    {
        var input = new TemplateSetCommentInput { ElementId = Id(_wall), Value = "mcp-value" };
        var preview = Execute(_fixture.Document, input, preview: true, source: OperationInvocationSource.Mcp);

        await Assert.That(preview.Error).IsNull().Because(preview.Error?.Code + ": " + preview.Error?.Message);
        await Assert.That(preview.Status).IsEqualTo(OperationExecutionStatus.Previewed);
        await Assert.That(preview.ApprovalToken).IsNotNull();
        RevitAssertions.ParameterEquals(_fixture.Document, _wall.Id, "Comments", "initial");

        using var second = new TemporaryRevitDocument(UiApplication.Application);
        var wrongDocument = Execute(second.Document, input, source: OperationInvocationSource.Mcp,
            approvalToken: preview.ApprovalToken);
        await Assert.That(wrongDocument.Error?.Code).IsEqualTo(OperationErrorCodes.ApprovalMismatch);
        await Assert.That(wrongDocument.Committed).IsFalse();
        RevitAssertions.ParameterEquals(_fixture.Document, _wall.Id, "Comments", "initial");

        var approved = Execute(_fixture.Document, input, source: OperationInvocationSource.Mcp,
            approvalToken: preview.ApprovalToken);
        await Assert.That(approved.Committed).IsTrue();
        await Assert.That(approved.Verification?.Status).IsEqualTo(OperationVerification.PassedStatus);
        RevitAssertions.ParameterEquals(_fixture.Document, _wall.Id, "Comments", "mcp-value");
    }

    private OperationDispatcher Dispatcher(Document document)
        => new(_registry, new RevitOperationRuntime(document, history: _history), _approvals);

    private OperationExecutionResult Execute(Document document, TemplateSetCommentInput input,
        bool preview = false, OperationInvocationSource source = OperationInvocationSource.Test,
        string? approvalToken = null)
        => Dispatcher(document).Execute(new OperationRequest(TemplateSetCommentOperation.StableId, input)
        {
            Source = source,
            Preview = preview,
            ApprovalToken = approvalToken,
            RequestId = "template-live-" + Guid.NewGuid().ToString("N").Substring(0, 8)
        });

    private static long Id(Element element) => element.Id.GetValue();
}

public sealed class TemplateSetCommentInput
{
    public long ElementId { get; set; }
    public string Value { get; set; } = string.Empty;
}

/// <summary>Test-only operation that writes one Comments parameter through the shared dispatcher.</summary>
public sealed class TemplateSetCommentOperation :
    IRevitOperation<TemplateSetCommentInput, string>,
    IVerifiableRevitOperation<TemplateSetCommentInput, string>
{
    public static readonly OperationId StableId = OperationId.Parse("template_fixture.set_comment");
    private static readonly OperationMetadata Details = new(
        StableId,
        "Set fixture comment",
        "Sets one Comments parameter for live dispatcher tests.",
        OperationKind.ModelWrite);

    public OperationMetadata Metadata => Details;

    public OperationValidationResult Validate(TemplateSetCommentInput input, OperationValidationContext context)
        => input.ElementId <= 0
            ? OperationValidationResult.Invalid("elementId", "Element id must be positive.")
            : OperationValidationResult.Success;

    public string Execute(TemplateSetCommentInput input, RevitOperationContext context)
    {
        var document = context.RequireDocument();
        var element = document.GetElement(ElementIdCompat.From(input.ElementId))
                      ?? throw new OperationException("element_not_found", "The fixture element is missing.");
        var parameter = element.LookupParameter("Comments")
                        ?? throw new OperationException("parameter_not_found", "The Comments parameter is missing.");
        if (!parameter.Set(input.Value))
            throw new OperationException("set_failed", "Revit rejected the Comments value.");
        return input.Value;
    }

    public OperationVerification Verify(TemplateSetCommentInput input, string result, RevitOperationContext context)
    {
        var document = context.RequireDocument();
        var actual = document.GetElement(ElementIdCompat.From(input.ElementId))
            ?.LookupParameter("Comments")?.AsString();
        return string.Equals(actual, input.Value, StringComparison.Ordinal)
            ? OperationVerification.Pass("The Comments value was read back.")
            : OperationVerification.Fail("The Comments value did not match.");
    }
}
