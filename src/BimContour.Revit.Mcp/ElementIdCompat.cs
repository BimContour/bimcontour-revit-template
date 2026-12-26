//-:cnd:noEmit
using Autodesk.Revit.DB;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp;

/// <summary>
///     Version-neutral <see cref="ElementId" /> construction for the ported commands. Revit 2024
///     deprecated the <c>int</c> constructor in favour of <c>long</c>. Every value is validated before
///     the version-specific constructor: Revit 2022–2023 must never receive a truncated 64-bit id.
/// </summary>
public static class ElementIdCompat
{
    /// <summary>Whether this target represents ElementId as a 64-bit value.</summary>
#if REVIT2024_OR_GREATER
    public const bool Supports64BitIds = true;
#else
    public const bool Supports64BitIds = false;
#endif

    /// <summary>Creates an element id from a 64-bit value, narrowing it for Revit 2022/2023.</summary>
    /// <exception cref="System.ArgumentOutOfRangeException">The value is not a valid id for this Revit version.</exception>
    public static ElementId From(long id)
    {
        ElementIdValue.EnsureSupported(id, Supports64BitIds);
#if REVIT2024_OR_GREATER
        return new ElementId(id);
#else
        return new ElementId((int)id);
#endif
    }
}
