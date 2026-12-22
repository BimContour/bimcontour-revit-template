using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Mcp.ViewModels;

/// <summary>
///     The MCP window: bridge state, the command table and the bridge settings.
/// </summary>
public sealed partial class McpMainViewModel : PluginMainViewModelBase
{
    private readonly McpRuntime _runtime;
    private readonly ILogger<McpMainViewModel> _logger;
    private Dispatcher? _uiDispatcher;
    private bool _formLoaded;
    private bool _suppressProfileChange;
    private bool _suppressPermissionSwitchChange;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private string _statusText = "Остановлен";

    [ObservableProperty]
    private string _portText = "8080";

    [ObservableProperty]
    private string _clientsText = "0";

    [ObservableProperty]
    private string _lastErrorText = string.Empty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _connectionText = string.Empty;

    [ObservableProperty]
    private string _portInput = "8080";

    [ObservableProperty]
    private bool _autoStart = true;

    [ObservableProperty]
    private bool _allowModifyingCommands = true;

    [ObservableProperty]
    private bool _allowCodeExecution = true;

    [ObservableProperty]
    private string _settingsMessage = string.Empty;

    [ObservableProperty]
    private bool _hasSkills;

    [ObservableProperty]
    private McpProfileOption? _selectedProfile;

    [ObservableProperty]
    private double _selectedProfileIndex;

    [ObservableProperty]
    private string _selectedProfileDescription = string.Empty;

    /// <summary>The profile choices shown above the command table.</summary>
    public IReadOnlyList<McpProfileOption> Profiles { get; }

    /// <summary>The maximum slider value: the index of the last profile.</summary>
    public double ProfileIndexMaximum => Math.Max(0, Profiles.Count - 1);

    /// <summary>The bridge commands shown in the table.</summary>
    public ObservableCollection<McpCommandRow> Commands { get; } = new();

    /// <summary>The skills the plugin modules registered, with their permission switches.</summary>
    public ObservableCollection<McpSkillRow> Skills { get; } = new();

    /// <summary>The last finished bridge requests, newest first.</summary>
    public ObservableCollection<McpRequestRow> Requests { get; } = new();

    private DispatcherTimer? _journalTimer;

    /// <summary>Creates the view model; subscribes to the runtime state changes.</summary>
    public McpMainViewModel(
        InstructionManager instruction,
        McpRuntime runtime,
        ILogger<McpMainViewModel> logger) : base(instruction)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        Profiles = McpToolProfiles.All
            .Select(profile => new McpProfileOption(profile, McpText.IsRussian))
            .ToList();
        _runtime.Changed += OnRuntimeChanged;
    }

    /// <summary>Re-reads the bridge state and, on first show, the settings form.</summary>
    public void Refresh()
    {
        _uiDispatcher ??= Dispatcher.CurrentDispatcher;

        var server = _runtime.Server;
        IsRunning = server?.IsRunning ?? false;
        StatusText = IsRunning ? "Работает" : "Остановлен";
        PortText = (server?.Port ?? _runtime.Settings.Mcp.Port).ToString();
        ClientsText = (server?.ConnectedClients ?? 0).ToString();
        LastErrorText = server?.LastError ?? string.Empty;
        HasError = LastErrorText.Length > 0;

        Commands.Clear();
        foreach (var descriptor in _runtime.Commands)
            Commands.Add(new McpCommandRow(descriptor, _runtime, OnToolPermissionChanged));

        Skills.Clear();
        foreach (var skill in _runtime.Skills)
            Skills.Add(new McpSkillRow(skill, _runtime));

        HasSkills = Skills.Count > 0;
        SyncSelectedProfile();

        RefreshJournal();
        _journalTimer ??= StartJournalTimer();

        ConnectionText = BuildConnectionText();

        if (_formLoaded) return;
        PortInput = _runtime.Settings.Mcp.Port.ToString();
        AutoStart = _runtime.Settings.Mcp.AutoStart;
        _suppressPermissionSwitchChange = true;
        try
        {
            AllowModifyingCommands = _runtime.Settings.Mcp.AllowModifyingCommands;
            AllowCodeExecution = _runtime.Settings.Mcp.AllowCodeExecution;
        }
        finally
        {
            _suppressPermissionSwitchChange = false;
        }

        _formLoaded = true;
    }

    partial void OnSelectedProfileIndexChanged(double value)
    {
        if (_suppressProfileChange) return;

        var index = (int)Math.Round(value);
        if (index < 0 || index >= Profiles.Count) return;

        var option = Profiles[index];
        if (!ReferenceEquals(SelectedProfile, option))
            SelectedProfile = option;
    }

    partial void OnSelectedProfileChanged(McpProfileOption? value)
    {
        if (value is null) return;

        SelectedProfileDescription = value.Description;
        if (_suppressProfileChange) return;

        if (!_runtime.ApplyToolProfile(value.Id))
        {
            _logger.LogWarning("MCP: профиль инструментов '{Profile}' не найден.", value.Id);
            return;
        }

        _suppressPermissionSwitchChange = true;
        try
        {
            AllowModifyingCommands = _runtime.Settings.Mcp.AllowModifyingCommands;
            AllowCodeExecution = _runtime.Settings.Mcp.AllowCodeExecution;
        }
        finally
        {
            _suppressPermissionSwitchChange = false;
        }

        Refresh();
    }

    partial void OnAllowModifyingCommandsChanged(bool value)
    {
        if (_suppressPermissionSwitchChange) return;
        SavePermissionSwitches();
    }

    partial void OnAllowCodeExecutionChanged(bool value)
    {
        if (_suppressPermissionSwitchChange) return;
        SavePermissionSwitches();
    }

    private void SavePermissionSwitches()
    {
        _runtime.SetPermissionSwitches(AllowModifyingCommands, AllowCodeExecution);
        OnToolPermissionChanged();
    }

    private void SyncSelectedProfile()
    {
        var profileId = _runtime.Settings.Mcp.ToolProfile;
        var option = Profiles.FirstOrDefault(candidate =>
                         string.Equals(candidate.Id, profileId, StringComparison.OrdinalIgnoreCase))
                     ?? Profiles.FirstOrDefault(candidate =>
                         string.Equals(candidate.Id, McpToolProfiles.Power, StringComparison.OrdinalIgnoreCase));
        if (option is not null)
            SetSelectedProfileOption(option);
    }

    private void OnToolPermissionChanged()
    {
        var custom = Profiles.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, McpToolProfiles.Custom, StringComparison.OrdinalIgnoreCase));
        if (custom is not null)
            SetSelectedProfileOption(custom);
    }

    private void SetSelectedProfileOption(McpProfileOption option)
    {
        var index = -1;
        for (var i = 0; i < Profiles.Count; i++)
        {
            var candidate = Profiles[i];
            candidate.IsSelected = ReferenceEquals(candidate, option);
            if (ReferenceEquals(candidate, option)) index = i;
        }

        if (index < 0) return;

        _suppressProfileChange = true;
        try
        {
            SelectedProfileIndex = index;
            SelectedProfile = option;
            SelectedProfileDescription = option.Description;
        }
        finally
        {
            _suppressProfileChange = false;
        }
    }

    [RelayCommand]
    private void StartBridge()
    {
        if (_runtime.StartBridge())
        {
            SettingsMessage = "Мост запущен на порту " + _runtime.Settings.Mcp.Port + ".";
        }
        else
        {
            SettingsMessage = _runtime.Server?.LastError ?? "Не удалось запустить мост.";
        }

        Refresh();
    }

    [RelayCommand]
    private void StopBridge()
    {
        _runtime.StopBridge();
        SettingsMessage = "Мост остановлен.";
        Refresh();
    }

    [RelayCommand]
    private void CopyConnection()
    {
        try
        {
            Clipboard.SetText(ConnectionText);
            SettingsMessage = "Конфигурация подключения скопирована.";
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MCP: не удалось скопировать конфигурацию в буфер обмена.");
            SettingsMessage = "Не удалось скопировать конфигурацию в буфер обмена.";
        }
    }

    [RelayCommand]
    private void SaveSettings()
    {
        if (!int.TryParse(PortInput.Trim(), out var port))
        {
            SettingsMessage = "Порт должен быть числом от 1 до 65535.";
            return;
        }

        if (!_runtime.ApplySettings(port, AutoStart, AllowModifyingCommands, AllowCodeExecution, out var error))
        {
            SettingsMessage = error ?? "Настройки не применены.";
            Refresh();
            return;
        }

        SettingsMessage = "Настройки сохранены.";
        _formLoaded = false;
        Refresh();
    }

    /// <summary>Rebuilds the journal rows when the bridge produced new requests.</summary>
    public void RefreshJournal()
    {
        var requests = _runtime.Requests;
        if (Requests.Count == requests.Count
            && (Requests.Count == 0
                || string.Equals(Requests[0].RequestId, requests[0].RequestId, StringComparison.Ordinal)))
            return;

        Requests.Clear();
        foreach (var entry in requests) Requests.Add(new McpRequestRow(entry));
    }

    private DispatcherTimer StartJournalTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => RefreshJournal();
        timer.Start();
        return timer;
    }

    private void OnRuntimeChanged(object? sender, EventArgs e)
    {
        var dispatcher = _uiDispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Refresh();
            return;
        }

        // The bridge raises state changes from its own threads; the window must update on the UI thread.
        dispatcher.BeginInvoke((Action)Refresh);
    }

    private static string BuildConnectionText()
    {
        var serverPath = ResolveServerPath().Replace("\\", "\\\\");

        // No --port: the server reads the bridge discovery file, so a fallback port or a second
        // Revit instance works without editing the client configuration.
        return "{\n"
               + "  \"mcpServers\": {\n"
               + "    \"bimcontour-revit\": {\n"
               + "      \"command\": \"" + serverPath + "\"\n"
               + "    }\n"
               + "  }\n"
               + "}";
    }

    private static string ResolveServerPath()
    {
        // Hot reload loads the module from bytes: Assembly.Location is empty there, and
        // Path.GetDirectoryName("") throws — the loader knows the deploy folder of the hot build.
        var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(McpPlugin).Assembly);

        // Release: <Addins>\<год>\BimContour.Revit.Host\ — the server sits once at the Add-ins root.
        // Debug:  <Addins>\<год>\BimContour.Revit.Host\<stamp>\ — same root, one level higher.
        var directory = new DirectoryInfo(assemblyDirectory);
        for (var depth = 0; depth < 6 && directory is not null; depth++, directory = directory.Parent)
        {
            var candidate = Path.Combine(
                directory.FullName, "BimContour.Revit.Mcp.Server", "BimContour.Revit.Mcp.Server.exe");
            if (File.Exists(candidate)) return candidate;

            if (directory.Name.Length == 4 && int.TryParse(directory.Name, out var year) && year is >= 2020 and <= 2100)
            {
                var addinsRoot = directory.Parent?.FullName ?? directory.FullName;
                return Path.Combine(addinsRoot, "BimContour.Revit.Mcp.Server", "BimContour.Revit.Mcp.Server.exe");
            }
        }

        var fallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Autodesk", "Revit", "Addins", "BimContour.Revit.Mcp.Server", "BimContour.Revit.Mcp.Server.exe");
        return fallback;
    }
}
