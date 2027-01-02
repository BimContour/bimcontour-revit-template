using System.IO;

namespace BimContour.Revit.Ui.Docs;

/// <summary>Published help pages keyed by the module's docs-for-user folder.</summary>
public static class InstructionPage
{
    /// <summary>Returns null for custom modules that ship only local documentation.</summary>
    public static string? Resolve(string docsRoot, bool isRussian)
    {
        var folder = docsRoot.Replace('\\', '/').TrimEnd('/');
        var module = Path.GetFileName(folder);
        if (module is "ru" or "en")
        {
            isRussian = module == "ru";
            module = Path.GetFileName(Path.GetDirectoryName(folder));
        }

        var page = module switch
        {
            "Sample" => "bimcontour-revit-template",
            "Mcp" => "mcp",
            "AssignerClass" => "bimcontour-revit-plugins/assigner-class",
            "CodeSchedules" => "bimcontour-revit-plugins/code-schedules",
            "CurtainWallRounding" => "bimcontour-revit-plugins/curtain-wall-rounding",
            "Cutoff" => "bimcontour-revit-plugins/cutoff",
            "DuplicateFinder" => "bimcontour-revit-plugins/duplicate-finder",
            "ElementArea" => "bimcontour-revit-plugins/element-area",
            "ElementLength" => "bimcontour-revit-plugins/element-length",
            "ElementVolume" => "bimcontour-revit-plugins/element-volume",
            "FilterAssigner" => "bimcontour-revit-plugins/filter-assigner",
            "LevelParameter" => "bimcontour-revit-plugins/level-parameter",
            "LinkedElementFinder" => "bimcontour-revit-plugins/linked-element-finder",
            "ModelComparer" => "bimcontour-revit-plugins/model-comparer",
            "ModelInitializator" => "bimcontour-revit-plugins/model-initializator",
            "MullionMerge" => "bimcontour-revit-plugins/mullion-merge",
            "PanelToWall" => "bimcontour-revit-plugins/panel-to-wall",
            "ParameterManager" => "bimcontour-revit-plugins/parameter-manager",
            "ParameterValidator" => "bimcontour-revit-plugins/parameter-validator",
            "RailingFlip" => "bimcontour-revit-plugins/railing-flip",
            "RoomPurpose" => "bimcontour-revit-plugins/room-purpose",
            "SectionParameter" => "bimcontour-revit-plugins/section-parameter",
            "SmartContour" => "bimcontour-revit-plugins/smart-contour",
            "SmartMarks" => "bimcontour-revit-plugins/smart-marks",
            "StubCode" => "bimcontour-revit-plugins/stub-code",
            "Tep" => "bimcontour-revit-plugins/tep",
            "WallByFace" => "bimcontour-revit-plugins/wall-by-face",
            _ => null
        };
        if (page is null) return null;
        var prefix = isRussian ? "" : "en/";
        return $"https://bimcontour.github.io/{prefix}projects/{page}/";
    }
}
