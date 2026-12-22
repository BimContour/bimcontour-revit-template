using System;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Ribbon;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Mcp;

/// <summary>
///     «MCP» plugin module: loaded by the BimContour.Revit.Host add-in, not registered directly with
///     Revit. It exposes the BimContour bridge to AI clients and lives in the «Основное» ribbon group.
/// </summary>
[UsedImplicitly]
public class McpPlugin : IBimContourUiPlugin
{
    private static readonly LocalizedText DisplayText = new("MCP", "MCP");
    private static readonly LocalizedText ButtonText = new("MCP\nмост", "MCP\nbridge");
    private static readonly LocalizedText ToolTipText = new(
        "Мост Model Context Protocol: ИИ-агент выполняет команды Revit через BimContour",
        "Model Context Protocol bridge: an AI agent executes Revit commands through BimContour");
    private static readonly LocalizedText DescriptionText = new(
        "Запускает локальный MCP-мост (127.0.0.1), через который ИИ-клиент — Claude Code, Claude Desktop или другой MCP-клиент — читает модель и выполняет команды Revit. Команды только на чтение выполняются сразу, изменяющие — сразу, если разрешены в окне плагина. В окне: состояние моста, порт, список команд и подключение.",
        "Starts the local MCP bridge (127.0.0.1) that lets an AI client — Claude Code, Claude Desktop or any MCP client — read the model and run Revit commands. Read-only commands run immediately, modifying ones run immediately when allowed in the plugin window. The window shows the bridge state, the port, the command list and the connection snippet.");

    private static ILogger<McpPlugin>? _logger;
    private static bool _isRussian = true;

    /// <inheritdoc />
    public string Name => "BimContour.Revit.Mcp";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "MCP";

    /// <summary>Localized ribbon button label with an explicit line break.</summary>
    public static string RibbonButtonText { get; private set; } = "MCP\nмост";

    /// <summary>Whether Revit runs in Russian.</summary>
    public static bool IsRussian => _isRussian;

    /// <inheritdoc />
    public void OnStartup(UIControlledApplication application)
    {
        ResolveNames(application.IsRussian());
        BimContourSkillContext.IsRussian = _isRussian;

        // The bridge and the ported command set answer in the Revit interface language.
        McpText.IsRussian = _isRussian;
        Host.Start(application.ControlledApplication);
        _logger = Host.GetService<ILogger<McpPlugin>>();
        _logger.LogInformation("MCP plugin started.");
        CreateRibbon(application);
    }

    /// <inheritdoc />
    public void OnShutdown(UIControlledApplication application)
    {
        _logger?.LogInformation("MCP plugin stopped.");

        McpManager.PersistGeometryIfShown();

        try
        {
            Host.TryGetService<McpRuntime>()?.Dispose();
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(exception, "MCP: не удалось остановить мост при завершении Revit.");
        }
    }

    /// <inheritdoc />
    public void OnUiApplicationAvailable(UIApplication uiApplication)
    {
        try
        {
            var runtime = Host.GetService<McpRuntime>();
            runtime.Initialize(uiApplication, _isRussian);
        }
        catch (Exception exception)
        {
            _logger?.LogError(exception, "MCP: мост не инициализирован.");
        }
    }

    private static void ResolveNames(bool isRussian)
    {
        _isRussian = isRussian;
        DisplayName = DisplayText.Resolve(isRussian);
        RibbonButtonText = ButtonText.Resolve(isRussian);
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();

        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Main.Resolve(isRussian));
        if (BimContourPanel.HasPushButton<StartupCommand>(panel)) return;

        var icons = RibbonIcons.For<StartupCommand>();
        panel.AddPushButton<StartupCommand>(RibbonButtonText)
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(isRussian))
            .SetLongDescription(DescriptionText.Resolve(isRussian));
    }
}
