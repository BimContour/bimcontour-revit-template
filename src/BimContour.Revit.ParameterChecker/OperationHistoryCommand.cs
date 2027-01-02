using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.ParameterChecker.Views;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.ParameterChecker;

/// <summary>Ribbon entry point of the local, redacted operation history window.</summary>
[UsedImplicitly]
[Transaction(TransactionMode.ReadOnly)]
public sealed class OperationHistoryCommand : HotCommand
{
    private static OperationHistoryWindow? _window;

    protected override void RunOwn(UIApplication application)
    {
        if (_window is null) _window = new OperationHistoryWindow(ParameterCheckerPlugin.IsRussian);
        _window.Refresh();
        _window.ShowOwned(application.MainWindowHandle);
    }
}
