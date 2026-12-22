namespace BimContour.Revit.Ui.Core.ElementFilter;

/// <summary>
///     How the category restriction and the parameter rules of an element filter combine:
///     <see cref="And" /> requires every part to match, <see cref="Or" /> accepts a match of any part.
/// </summary>
public enum ElementFilterLogic
{
    And,

    Or
}
