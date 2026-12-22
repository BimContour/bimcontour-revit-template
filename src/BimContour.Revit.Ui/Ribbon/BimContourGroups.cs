using System.Collections.Generic;
using BimContour.Revit.Ui.Localization;

namespace BimContour.Revit.Ui.Ribbon;

/// <summary>
///     The functional groups of the shared "BimContour" tab and their localized panel names.
///     Every module that adds ribbon buttons belongs to exactly one group: its buttons live on the
///     group's panel, which the host creates before the modules start and every module reuses (see
///     <see cref="BimContourPanel"/>). <see cref="Ordered"/> is the default left-to-right panel
///     order, independent of the module load order; the RibbonSettings module may apply a
///     user-defined order from its settings.
///     The names are the single source of truth here — a per-module copy could drift between
///     languages and split one group into two panels.
/// </summary>
public static class BimContourGroups
{
    /// <summary>The main group: Mcp and the RibbonSettings module's ribbon-settings button.</summary>
    public static readonly LocalizedText Main = new("Основное", "Main");

    /// <summary>Semantic-model plugins: CodeSchedules, AssignerClass, ParameterValidator.</summary>
    public static readonly LocalizedText SemanticModel = new("Семантическая модель", "Semantic model");

    /// <summary>Parameter plugins: ParameterManager, LevelParameter, SectionParameter, FilterAssigner, RoomPurpose, StubCode.</summary>
    public static readonly LocalizedText Parameters = new("Параметры", "Parameters");

    /// <summary>Model plugins: ModelInitializator, ElementLength, ElementArea, RailingFlip, PanelToWall, LinkedElementFinder, DuplicateFinder, ModelComparer, WallByFace, SmartContour, SmartMarks, Tep, Cutoff, MullionMerge.</summary>
    public static readonly LocalizedText Model = new("Модель", "Model");

    /// <summary>
    ///     The ribbon panels in their default left-to-right order; the host creates them before the
    ///     modules start, and the RibbonSettings module can reorder them from user settings.
    /// </summary>
    public static IReadOnlyList<LocalizedText> Ordered { get; } = new[] { Main, SemanticModel, Parameters, Model };
}
