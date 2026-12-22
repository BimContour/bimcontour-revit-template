using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp;

/// <summary>
///     Version-neutral <see cref="ElementId" /> construction for the ported commands. Revit 2024
///     deprecated the <c>int</c> constructor in favour of <c>long</c>; the ported code passes 32-bit
///     ids on Revit 2022/2023 and 64-bit ids everywhere, so the branch follows the target year.
/// </summary>
public static class ElementIdCompat
{
    /// <summary>Creates an element id from a 64-bit value, narrowing it for Revit 2022/2023.</summary>
    public static ElementId From(long id)
    {
#if REVIT2024_OR_GREATER
        return new ElementId(id);
#else
        return new ElementId(unchecked((int)id));
#endif
    }
}
