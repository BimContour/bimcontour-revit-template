using Autodesk.Revit.DB;

namespace BimContour.Revit.Sample.Tests.Fixtures;

/// <summary>Small deterministic element builder used by live operation fixtures.</summary>
public sealed class RevitElementBuilder
{
    public const string CommentsParameter = "Comments";
    private readonly Document _document;

    public RevitElementBuilder(Document document)
        => _document = document ?? throw new ArgumentNullException(nameof(document));

    public Level AddLevel(double elevationMetres = 0, string name = "Fixture Level")
    {
        var level = Level.Create(_document, elevationMetres);
        if (!string.IsNullOrWhiteSpace(name)) level.Name = name;
        return level;
    }

    public Wall AddWall(Level level, double x1, double y1, double x2, double y2, string? comments = null)
    {
        if (level is null) throw new ArgumentNullException(nameof(level));
        var wall = Wall.Create(_document, Line.CreateBound(new XYZ(x1, y1, 0), new XYZ(x2, y2, 0)),
            level.Id, false);
        if (comments is not null) SetText(wall, CommentsParameter, comments);
        return wall;
    }

    public static void SetText(Element element, string parameterName, string value)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        var parameter = element.LookupParameter(parameterName)
                        ?? throw new InvalidOperationException("Parameter '" + parameterName + "' was not found on the fixture element.");
        if (!parameter.Set(value))
            throw new InvalidOperationException("Parameter '" + parameterName + "' rejected the fixture value.");
    }

    public static string? ReadText(Element element, string parameterName)
        => element?.LookupParameter(parameterName)?.AsString();

    public static void Pin(Element element) => element.Pinned = true;

    public static Group GroupElements(Document document, IEnumerable<ElementId> elementIds)
        => document.Create.NewGroup(elementIds.ToList());
}
