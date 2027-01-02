using BimContour.Revit.Sample.Tests.Fixtures;
using Nice3point.TUnit.Revit;
using Nice3point.TUnit.Revit.Limiters;

namespace BimContour.Revit.Sample.Tests;

/// <summary>Minimal Revit API smoke test built on the reusable live-test fixtures.</summary>
[ParallelLimiter<RevitParallelLimit>]
public sealed class SampleTests : RevitApiTest
{
    private TemporaryRevitDocument _fixture = null!;
    private Wall _wall = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _fixture = new TemporaryRevitDocument(Application);
        var builder = new RevitElementBuilder(_fixture.Document);
        _fixture.Run("Seed model", _ =>
        {
            var level = builder.AddLevel(0, "Fixture level");
            _wall = builder.AddWall(level, 0, 0, 5, 0, "initial");
        });
    }

    [After(Test)]
    public void CloseModel() => _fixture?.Dispose();

    [Test]
    public async Task RevitTestAsync()
    {
        await Assert.That(_fixture.Document.IsValidObject).IsTrue();
        RevitAssertions.ElementExists(_fixture.Document, _wall.Id);
        RevitAssertions.ParameterEquals(_fixture.Document, _wall.Id, RevitElementBuilder.CommentsParameter, "initial");
    }
}
