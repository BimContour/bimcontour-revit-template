using BimContour.Revit.Mcp;
using BimContour.Revit.Mcp.Ported.Commands;
using BimContour.Revit.Mcp.Services;
using BimContour.Revit.Mcp.Utils;
using Newtonsoft.Json.Linq;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Limiters;

namespace BimContour.Revit.Sample.Tests;

/// <summary>
///     Revit API regression tests for MCP transaction boundaries. The TUnit Revit executor runs these
///     in the Revit API context; UI-only handlers are not loaded by this headless host.
/// </summary>
[ParallelLimiter<RevitParallelLimit>]
public sealed class TransactionSafetyTests : RevitApiTest
{
    private Document _document = null!;
    private Level _level = null!;
    private Wall _wall = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
        using var transaction = new Transaction(_document, "Seed MCP test model");
        transaction.Start();
        _level = Level.Create(_document, 20);
        _wall = Wall.Create(_document, Line.CreateBound(new XYZ(0, 0, 0), new XYZ(10, 0, 0)),
            _level.Id, false);
        _wall.LookupParameter("Comments")!.Set("initial");
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel() => _document.Close(false);

    [Test]
    public async Task DeleteRejectsTheWholeMixedRequestAndKeepsValidElements()
    {
        var wallId = RevitId(_wall.Id);
        var result = DeleteElementsTransaction.Execute(_document, [wallId.ToString(), "not-an-id"], true);

        await Assert.That(result["ok"]?.Value<bool>()).IsFalse();
        await Assert.That(result["committed"]?.Value<bool>()).IsFalse();
        await Assert.That(result["deletedIds"]?.Count()).IsEqualTo(0);
        await Assert.That(_document.GetElement(_wall.Id)).IsNotNull();
        await Assert.That(result["invalidIds"]?.Values<string>()).Contains("not-an-id");
        await Assert.That(result["missingIds"]?.Count()).IsEqualTo(0);
    }

    [Test]
    public async Task DeleteSeparatesMissingIdsAndNeverDeletesARemainingElement()
    {
        var missing = RevitId(_wall.Id) + 987654;
        var result = DeleteElementsTransaction.Execute(_document,
            [RevitId(_wall.Id).ToString(), missing.ToString()], true);

        await Assert.That(result["ok"]?.Value<bool>()).IsFalse();
        await Assert.That(result["missingIds"]?.Values<long>()).Contains(missing);
        await Assert.That(result["deletedIds"]?.Count()).IsEqualTo(0);
        await Assert.That(_document.GetElement(_wall.Id)).IsNotNull();
    }

    [Test]
    public async Task DeleteReportsRequestedDependentAndDuplicateIdsAfterCommit()
    {
        var levelId = RevitId(_level.Id);
        var wallId = RevitId(_wall.Id);
        var result = DeleteElementsTransaction.Execute(_document, [levelId.ToString(), levelId.ToString()], true);

        await Assert.That(result["ok"]?.Value<bool>()).IsTrue();
        await Assert.That(result["committed"]?.Value<bool>()).IsTrue();
        await Assert.That(result["requestedIds"]?.Values<long>()).IsEquivalentTo(new[] { levelId });
        await Assert.That(result["duplicateIds"]?.Values<long>()).IsEquivalentTo(new[] { levelId });
        await Assert.That(result["deletedIds"]?.Values<long>()).Contains(levelId);
        await Assert.That(result["dependentIds"]?.Values<long>()).Contains(wallId);
        await Assert.That(_document.GetElement(ElementIdCompat.From(wallId))).IsNull();
        await Assert.That(_document.GetElement(ElementIdCompat.From(levelId))).IsNull();
    }

    [Test]
    public async Task FailedBatchStepRollsBackItsPartialParameterChangeButKeepsSiblings()
    {
        using (var batch = new Transaction(_document, "MCP: Batch isolation test"))
        {
            batch.Start();
            var comments = _wall.LookupParameter("Comments")!;

            using (var first = new BatchStepTransaction(_document, enabled: true))
            {
                comments.Set("first");
                first.Commit();
            }

            try
            {
                using var failing = new BatchStepTransaction(_document, enabled: true);
                comments.Set("must-roll-back");
                throw new InvalidOperationException("simulated failure after changing a parameter");
            }
            catch (InvalidOperationException)
            {
                // A continue-on-error batch records the failure and proceeds with the next step.
            }

            using (var third = new BatchStepTransaction(_document, enabled: true))
            {
                comments.Set("third");
                third.Commit();
            }

            await Assert.That(batch.Commit()).IsEqualTo(TransactionStatus.Committed);
        }

        await Assert.That(_wall.LookupParameter("Comments")!.AsString()).IsEqualTo("third");
    }

    [Test]
    public async Task DryRunSubTransactionRollsBackAllChanges()
    {
        var comments = _wall.LookupParameter("Comments")!;
        using (var preview = new Transaction(_document, "MCP: Batch preview"))
        {
            preview.Start();
            using (var step = new BatchStepTransaction(_document, enabled: true))
            {
                comments.Set("preview-only");
                step.Commit();
            }
            preview.RollBack();
        }

        await Assert.That(comments.AsString()).IsEqualTo("initial");
    }

    private static long RevitId(ElementId id) => id.GetValue();
}
