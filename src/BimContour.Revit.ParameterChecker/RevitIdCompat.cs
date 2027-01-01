using Autodesk.Revit.DB;

namespace BimContour.Revit.ParameterChecker;

/// <summary>Version-neutral conversion between Revit element ids and the Core model's 64-bit ids.</summary>
internal static class RevitIdCompat
{
    public static long ToInt64(ElementId id)
    {
#if REVIT2024_OR_GREATER
        return id.Value;
#else
        return id.IntegerValue;
#endif
    }

    /// <summary>Creates an id for this Revit version; rejects ids that would be truncated before 2024.</summary>
    public static ElementId FromInt64(long value)
    {
        if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value), "Element ids must be positive.");
#if REVIT2024_OR_GREATER
        return new ElementId(value);
#else
        if (value > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), "This Revit version supports only 32-bit element ids.");
        return new ElementId((int)value);
#endif
    }
}
