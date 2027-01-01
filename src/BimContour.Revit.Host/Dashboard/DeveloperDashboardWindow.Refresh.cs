namespace BimContour.Revit.Host.Dashboard;

public sealed partial class DeveloperDashboardWindow
{
    internal void RefreshDashboard() => _viewModel.Refresh();
}
