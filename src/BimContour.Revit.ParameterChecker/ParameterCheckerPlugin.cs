using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterChecker;

/// <summary>
///     Reference module loaded by the host: a ribbon button opens a localized read-only results
///     window and the same checks are exposed through the optional MCP skill.
/// </summary>
[UsedImplicitly]
public sealed class ParameterCheckerPlugin : IBimContourPlugin
{
    private static readonly LocalizedText ButtonText = new("Проверка\nпараметров", "Parameter\nchecker");
    private static readonly LocalizedText ToolTipText = new(
        "Проверить параметры выделенных элементов",
        "Check parameters of the selected elements");
    private static readonly LocalizedText DescriptionText = new(
        "Открывает таблицу нарушений: отсутствующие обязательные параметры, пустые значения и настроенные заглушки. Проверка только читает модель и умеет выделять проблемные элементы в Revit.",
        "Opens the results table: missing required parameters, empty values and configured placeholders. The check only reads the model and can select the affected elements in Revit.");
    private static readonly LocalizedText SetButtonText = new("Задать\nпараметр", "Set\nparameter");
    private static readonly LocalizedText SetToolTipText = new(
        "Задать текстовый параметр выбранных элементов",
        "Set a text parameter of the selected elements");
    private static readonly LocalizedText SetDescriptionText = new(
        "Открывает диалог ввода имени и значения строкового параметра. Запись выполняется одной транзакцией с прогрессом, отменой и проверкой результата. Неподходящие элементы пропускаются.",
        "Opens a dialog for a text parameter name and value. The write runs in one transaction with progress, cancellation and read-back verification. Unsupported elements are skipped.");
    private static readonly LocalizedText HistoryButtonText = new("История\nопераций", "Operation\nhistory");
    private static readonly LocalizedText HistoryToolTipText = new(
        "Открыть локальную историю операций",
        "Open the local operation history");
    private static readonly LocalizedText HistoryDescriptionText = new(
        "Показывает обезличенные записи запусков операций из ленты и MCP: время, идентификатор, итог, счётчики изменений, проверку и код ошибки. Значения параметров и пути к моделям в журнал по умолчанию не попадают.",
        "Shows redacted ribbon and MCP operation runs: time, id, outcome, change counts, verification and error code. Raw parameter values and model paths are not written to the default log.");

    private ILogger<ParameterCheckerPlugin>? _logger;
    private OperationRegistrationHandle? _operationRegistration;

    /// <summary>The module identifier used in log messages and diagnostics.</summary>
    public string Name => "BimContour.Revit.ParameterChecker";

    /// <summary>Whether the Revit session uses the Russian interface.</summary>
    public static bool IsRussian { get; private set; } = true;

    /// <summary>Localized module and window title.</summary>
    public static string DisplayName { get; private set; } = new ParameterCheckerText(true).WindowTitle;

    /// <inheritdoc />
    public void OnStartup(UIControlledApplication application)
    {
        IsRussian = application.IsRussian();
        DisplayName = new ParameterCheckerText(IsRussian).WindowTitle;
        Host.Start(application.ControlledApplication);
        _logger = Host.GetService<ILogger<ParameterCheckerPlugin>>();
        _operationRegistration = OperationHub.Registry.Register(Name, new[]
        {
            RevitOperationRegistration.Create(
                new SetTextParameterOperation(IsRussian),
                new OperationRegistrationOptions { ExposeToMcp = true })
        });
        _logger.LogInformation("ParameterChecker started.");

        // A replacement hot build reuses the ribbon button that belongs to the startup assembly.
        if (HotReloadRuntime.IsStartingHotModule) return;
        CreateRibbon(application);
    }

    /// <inheritdoc />
    public void OnShutdown(UIControlledApplication application)
    {
        // A stale hot build disposes its own generation only: the newer build registered under
        // the same owner remains in the shared registry.
        _operationRegistration?.Dispose();
        _operationRegistration = null;
        ParameterCheckerManager.PersistGeometryIfShown();
        _logger?.LogInformation("ParameterChecker stopped.");
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Parameters.Resolve(IsRussian));
        var icons = RibbonIcons.For<CheckParametersCommand>();
        if (!BimContourPanel.HasPushButton<CheckParametersCommand>(panel))
        {
            panel.AddPushButton<CheckParametersCommand>(ButtonText.Resolve(IsRussian))
                .SetImage(icons.Small)
                .SetLargeImage(icons.Large)
                .SetToolTip(ToolTipText.Resolve(IsRussian))
                .SetLongDescription(DescriptionText.Resolve(IsRussian));
        }

        if (!BimContourPanel.HasPushButton<SetTextParameterCommand>(panel))
        {
            panel.AddPushButton<SetTextParameterCommand>(SetButtonText.Resolve(IsRussian))
                .SetImage(icons.Small)
                .SetLargeImage(icons.Large)
                .SetToolTip(SetToolTipText.Resolve(IsRussian))
                .SetLongDescription(SetDescriptionText.Resolve(IsRussian));
        }

        if (!BimContourPanel.HasPushButton<OperationHistoryCommand>(panel))
        {
            panel.AddPushButton<OperationHistoryCommand>(HistoryButtonText.Resolve(IsRussian))
                .SetImage(icons.Small)
                .SetLargeImage(icons.Large)
                .SetToolTip(HistoryToolTipText.Resolve(IsRussian))
                .SetLongDescription(HistoryDescriptionText.Resolve(IsRussian));
        }
    }
}
