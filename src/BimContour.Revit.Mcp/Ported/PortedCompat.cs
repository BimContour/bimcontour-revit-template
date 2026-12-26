//-:cnd:noEmit
#nullable enable
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Ported;

/// <summary>
///     Revit-version compatibility for the command kernel ported from KenLP/RevitMCPServer. The
///     upstream code targets Revit 2025-2027 and uses members that do not exist on Revit 2022/2023
///     (<see cref="ElementId.Value" /> since 2024, <see cref="Category.BuiltInCategory" /> since
///     2023). The ported command files call these helpers instead so one source builds for every
///     supported year.
/// </summary>
public static class PortedCompat
{
    /// <summary>The 64-bit value of an element id, narrowed on Revit 2022/2023.</summary>
    /// <param name="id">The element id.</param>
    public static long IdValue(this ElementId id)
    {
        if (id is null) throw new ArgumentNullException(nameof(id));
#if REVIT2024_OR_GREATER
        return id.Value;
#else
        return id.IntegerValue;
#endif
    }

    /// <summary>The built-in category an element category is identified by.</summary>
    /// <param name="category">The category.</param>
    public static BuiltInCategory BuiltInCategoryOf(this Category category)
    {
        if (category is null) throw new ArgumentNullException(nameof(category));
#if REVIT2023_OR_GREATER
        return category.BuiltInCategory;
#else
        return (BuiltInCategory)category.Id.IntegerValue;
#endif
    }
}
