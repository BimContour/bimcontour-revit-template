//-:cnd:noEmit
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Marks a plugin-created view or schedule with the <see cref="GroupValue"/> value in the
///     document's own Project Browser grouping parameters, so everything the plugins create is
///     easy to find in one place in the browser. The parameters are taken from the document's
///     current browser organization for views (or schedules), not from a hard-coded list, so the
///     same run works in any template that groups by a project text parameter.
/// </summary>
/// <remarks>
///     Raw Revit API on purpose: <c>BimContour.Revit.Ui</c> stays free of the modules' sealed
///     dependencies, so it cannot use the <c>Nice3point.Revit.Extensions</c> accessors.
/// </remarks>
public static class CheckGroupMarker
{
    /// <summary>The value written into the grouping parameters.</summary>
    public const string GroupValue = "ПРОВЕРКА";

    /// <summary>
    ///     Writes <see cref="GroupValue"/> into every text grouping parameter the view has. Only
    ///     project/shared parameters are written: built-in ones (a negative element id) carry real
    ///     data — a view name, a discipline, a family — and are left alone. Best-effort: a missing
    ///     organization, a parameter the view lacks or a read-only parameter is skipped silently,
    ///     because grouping is cosmetic and must never break view creation.
    /// </summary>
    public static void Mark(Document document, View view)
    {
        try
        {
            var organization = view is ViewSchedule
                ? BrowserOrganization.GetCurrentBrowserOrganizationForSchedules(document)
                : BrowserOrganization.GetCurrentBrowserOrganizationForViews(document);
            if (organization is null) return; // no grouping configured at all

            var groupingIds = GroupingParameterIds(organization, view.Id);
            foreach (var parameter in view.Parameters.Cast<Parameter>())
            {
                if (!groupingIds.Contains(parameter.Id)) continue;
                if (ElementIdValue(parameter.Id) < 0) continue;
                if (parameter.IsReadOnly) continue;
                if (parameter.StorageType != StorageType.String) continue;

                parameter.Set(GroupValue);
            }
        }
        catch
        {
            // Swallowed by design: see the summary above.
        }
    }

    /// <summary>
    ///     The ids of the grouping parameters the organization uses to place the element, across
    ///     every folder level. A folder item in Revit 2026+ carries the full parameter id path —
    ///     reference parameters followed by the grouping parameter, whose value determines the
    ///     folder — while earlier versions expose one parameter id per folder item.
    /// </summary>
    private static HashSet<ElementId> GroupingParameterIds(BrowserOrganization organization, ElementId elementId)
    {
        var ids = new HashSet<ElementId>();
        foreach (var item in organization.GetFolderItems(elementId))
        {
            if (!item.IsValidObject) continue;
#if REVIT2026_OR_GREATER
            var path = item.GetGroupingParameterIdPath();
            if (path.Count > 0) ids.Add(path[path.Count - 1]);
#else
            if (item.ElementId != ElementId.InvalidElementId) ids.Add(item.ElementId);
#endif
        }

        return ids;
    }

    private static long ElementIdValue(ElementId id)
    {
#if REVIT2024_OR_GREATER
        return id.Value;
#else
        return id.IntegerValue;
#endif
    }
}
