namespace BimContour.Revit.Ui.Core.Tables;

/// <summary>How several conditions of one column filter combine.</summary>
public enum ColumnFilterLogic
{
    /// <summary>Every complete condition must match the row.</summary>
    All,

    /// <summary>At least one complete condition must match the row.</summary>
    Any
}
