using Autodesk.Revit.DB;

namespace BimContour.Revit.Sample.Tests.Fixtures;

/// <summary>Readable assertions over actual model state after a live transaction.</summary>
public static class RevitAssertions
{
    public static void ElementExists(Document document, ElementId id)
    {
        if (document.GetElement(id) is null)
            throw new RevitAssertionException("Expected element " + id + " to exist in '" + document.Title + "'.");
    }

    public static void ElementMissing(Document document, ElementId id)
    {
        if (document.GetElement(id) is not null)
            throw new RevitAssertionException("Expected element " + id + " to be absent from '" + document.Title + "'.");
    }

    public static void ParameterEquals(Document document, ElementId id, string parameterName, string expected)
    {
        var element = document.GetElement(id)
                      ?? throw new RevitAssertionException("Element " + id + " is missing.");
        var actual = element.LookupParameter(parameterName)?.AsString();
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new RevitAssertionException(
                "Expected parameter '" + parameterName + "' on element " + id + " to be '" + expected
                + "', but the model stores '" + actual + "'.");
    }

    public static void ParameterMissing(Document document, ElementId id, string parameterName)
    {
        var element = document.GetElement(id)
                      ?? throw new RevitAssertionException("Element " + id + " is missing.");
        if (element.LookupParameter(parameterName) is not null)
            throw new RevitAssertionException("Expected parameter '" + parameterName + "' to be absent from element " + id + ".");
    }

    public static void IsTrue(bool condition, string message)
    {
        if (!condition) throw new RevitAssertionException(message);
    }
}

public sealed class RevitAssertionException : Exception
{
    public RevitAssertionException(string message) : base(message) { }
}
