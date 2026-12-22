using BimContour.Revit.Sample.Core;

namespace BimContour.Revit.Sample.Core.Tests;

/// <summary>
///     Provides unit tests for the domain layer.
/// </summary>
public sealed class SampleTextTests
{
    [Test]
    public async Task Greeting_ReturnsFormattedText()
    {
        var text = new SampleText("Revit");

        var result = text.Greeting();

        await Assert.That(result).IsEqualTo("Hello, Revit!");
    }

    [Test]
    public async Task Constructor_EmptyName_Throws()
    {
        await Assert.That(() => new SampleText(" ")).Throws<ArgumentException>();
    }
}
