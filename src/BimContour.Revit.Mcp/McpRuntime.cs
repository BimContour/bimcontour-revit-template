using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Mcp.Bridge;
using BimContour.Revit.Mcp.Core.Bridge;
using BimContour.Revit.Mcp.ViewModels;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Mcp;

/// <summary>
///     Owns the bridge for the whole Revit session: builds the command registry on the Revit thread,
///     starts and stops the listener and persists the bridge settings. The plugin window and the
///     bridge share this single object, so a start from the ribbon and a start from the window cannot
///     produce two listeners.
/// </summary>
public sealed class McpRuntime : IDisposable
{
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<McpRuntime> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly object _sync = new();

    private AppSettings _settings;
    private McpCommandRegistry? _registry;
    private McpBridgeServer? _server;
    private McpSkillExecutor? _skillExecutor;
    private PortedCommandExecutor? _portedExecutor;
    private OperationMcpExecutor? _operationExecutor;
    private OperationMcpCommands? _operationCommands;
    private Ported.DialogMonitor? _dialogMonitor;
    private UIApplication? _targetApplication;

    private static void OnViewActivated(object? sender, Autodesk.Revit.UI.Events.ViewActivatedEventArgs args)
        => DocumentTarget.Activate(args.CurrentActiveView?.Document);

    private UIApplication? _dialogApplication;
    private readonly McpSkillCatalog _skillCatalog;
    private bool _initialized;
    private bool _isRussian;
    private string? _revitVersion;

    /// <summary>Creates the runtime with the persisted settings.</summary>
    public McpRuntime(
        JsonSettingsStore<AppSettings> store,
        ILogger<McpRuntime> logger,
        ILoggerFactory loggerFactory)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _settings = store.Load();
        if (store.LastLoadFailed)
            _logger.LogWarning(
                "MCP settings could not be read ({Error}). Using the read-only Audit defaults; the previous file is preserved as a backup on the next save.",
                store.LastLoadError);
        _skillCatalog = new McpSkillCatalog(loggerFactory.CreateLogger<McpSkillCatalog>());
    }

    /// <summary>Raised when the bridge state or settings change (possibly from a bridge thread).</summary>
    public event EventHandler? Changed;

    /// <summary>The current settings; changes go through <see cref="ApplySettings" />.</summary>
    public AppSettings Settings => _settings;

    /// <summary>Whether <see cref="Initialize" /> has built the registry and the bridge.</summary>
    public bool IsInitialized
    {
        get
        {
            lock (_sync) return _initialized;
        }
    }

    /// <summary>The bridge, or <see langword="null" /> until the UI application is delivered.</summary>
    public McpBridgeServer? Server
    {
        get
        {
            lock (_sync) return _server;
        }
    }

    /// <summary>The command descriptors, for the window's command table (skills have their own tab).</summary>
    public IReadOnlyList<McpCommandDescriptor> Commands
    {
        get
        {
            lock (_sync) return _registry?.Descriptors(includeSkills: false) ?? Array.Empty<McpCommandDescriptor>();
        }
    }

    /// <summary>The last finished bridge requests, newest first, for the window's journal tab.</summary>
    public IReadOnlyList<BridgeRequestEntry> Requests => Server?.Requests ?? Array.Empty<BridgeRequestEntry>();

    /// <summary>The skills the plugin modules registered, with the user's permission state.</summary>
    public IReadOnlyList<McpSkillInfo> Skills
    {
        get
        {
            lock (_sync)
            {
                var permissions = _settings.Mcp.SkillPermissions;
                return _skillCatalog.All()
                    .Select(skill => new McpSkillInfo(
                        skill.Id,
                        skill.Plugin,
                        skill.Name,
                        skill.Description,
                        skill.IsReadOnly,
                        permissions.TryGetValue(skill.Id, out var allowed) && allowed))
                    .ToList();
            }
        }
    }

    /// <summary>
    ///     Builds the command registry and the bridge and starts the listener when the settings ask
    ///     for it. Must be called on the Revit thread: the commands create external events.
    /// </summary>
    public void Initialize(UIApplication uiApplication, bool isRussian)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));

        lock (_sync)
        {
            if (_initialized) return;

            _targetApplication = uiApplication;
            DocumentTarget.Activate(uiApplication.ActiveUIDocument?.Document);
            uiApplication.ViewActivated += OnViewActivated;
            _isRussian = isRussian;
            BimContourSkillContext.IsRussian = isRussian;

            // The ported commands read the language from here.
            McpText.IsRussian = isRussian;
            _skillExecutor = new McpSkillExecutor();
            var skills = new McpSkillCommands(_skillExecutor, SnapshotSkillPermissions, _skillCatalog);

            // The command kernel ported from KenLP/RevitMCPServer is a separate registry: its tools
            // share the bridge's transport and metadata catalog, while each execution goes through the
            // ported dispatcher with its own transaction, dry-run, approval and audit policy.
            var portedRegistry = new Ported.Commands.CommandRegistry();
            portedRegistry.RegisterDefaults();
            portedRegistry.Register(new Ported.Commands.RecipeModelHealthTriageCommand());
            portedRegistry.Register(new Ported.Commands.RecipeClashReviewCommand());
            portedRegistry.Register(new Ported.Commands.RecipeDocumentationAuditCommand());
            Ported.PackLoader.LoadAll(portedRegistry, message => _logger.LogInformation("{Message}", message));

            var auditSettings = Ported.AuditConfig.Load();
            foreach (var error in auditSettings.Errors)
                _logger.LogWarning("MCP: конфигурация аудита: {Error}", error);
            var auditLog = new Ported.AuditLog(auditSettings, message => _logger.LogInformation("{Message}", message));
            _operationExecutor = new OperationMcpExecutor(
                OperationHub.Registry,
                auditSettings.Enabled ? auditLog : null,
                () => _settings.Mcp.AllowModifyingCommands);
            _operationCommands = new OperationMcpCommands(
                OperationHub.Registry,
                _operationExecutor,
                IsOperationToolEnabled);

            var dialogSettings = Ported.DialogPolicyConfig.Load();
            foreach (var error in dialogSettings.Errors)
                _logger.LogWarning("MCP: конфигурация диалогов: {Error}", error);
            if (dialogSettings.Enabled)
            {
                _dialogMonitor = new Ported.DialogMonitor(dialogSettings, message => _logger.LogInformation("{Message}", message));
                try
                {
                    uiApplication.DialogBoxShowing += _dialogMonitor.OnDialogBoxShowing;
                    _dialogApplication = uiApplication;
                }
                catch (Exception exception)
                {
                    _logger.LogWarning(exception, "MCP: не удалось подписаться на DialogBoxShowing.");
                }
            }

            _portedExecutor = new PortedCommandExecutor(
                portedRegistry,
                new Ported.WriteGateOptions
                {
                    VerifyFailure = auditSettings.VerifyFailure,
                    Mutation = auditSettings.MutationMode,
                    ConfirmDeletes = auditSettings.ConfirmDeletes,
                },
                auditSettings.Enabled ? auditLog : null,
                _dialogMonitor);

            var commands = new List<IRevitMcpCommand>(McpCommandFactory.Create(uiApplication));
            commands.AddRange(PortedMcpCommandFactory.Create(_portedExecutor, portedRegistry, IsKernelToolEnabled));
            _registry = new McpCommandRegistry(commands, isRussian, skills, _operationCommands);

            _server = new McpBridgeServer(
                _registry,
                () => _settings.Mcp.AllowModifyingCommands,
                () => _settings.Mcp.AllowCodeExecution,
                BridgeDiscovery.CreateToken(),
                _loggerFactory.CreateLogger<McpBridgeServer>(),
                _portedExecutor,
                IsToolEnabled,
                IsKernelToolEnabled);
            _server.StateChanged += OnServerStateChanged;

            _revitVersion = uiApplication.Application.VersionNumber;

            _initialized = true;
        }

        if (_settings.Mcp.AutoStart) StartBridge();
    }

    /// <summary>
    ///     Starts the listener on the configured port, falling back to the next free ports when it is
    ///     busy, and publishes the discovery file the stdio client reads. Returns false when no port of
    ///     the range could be bound.
    /// </summary>
    public bool StartBridge()
    {
        var server = Server;
        if (server is null) return false;

        var started = TryStart(server, _settings.Mcp.Port);
        _portedExecutor?.AcceptRequests(started);
        if (started) WriteDiscovery(server);
        else DeleteDiscovery(server);

        RaiseChanged();
        return started;
    }

    /// <summary>Stops the listener, disconnects the clients and removes the discovery file.</summary>
    public void StopBridge()
    {
        var server = Server;
        if (server is { IsRunning: true }) DeleteDiscovery(server);
        _portedExecutor?.AcceptRequests(false);
        server?.Stop();
        RaiseChanged();
    }

    /// <summary>Persists the user's permission for one skill; the bridge reads it on the next request.</summary>
    /// <param name="skillId">The skill id registered by its plugin.</param>
    /// <param name="allowed">Whether the AI client may list and call the skill.</param>
    public void SetSkillPermission(string skillId, bool allowed)
    {
        if (string.IsNullOrWhiteSpace(skillId)) return;

        lock (_sync)
        {
            _settings.Mcp.SkillPermissions[skillId] = allowed;
            _store.Save(_settings);
        }
    }

    /// <summary>Whether the AI client may list and call an exact MCP tool.</summary>
    /// <param name="toolName">The MCP tool name (not a bare kernel command name).</param>
    public bool IsToolAllowed(string toolName)
    {
        lock (_sync)
        {
            if (_operationCommands is not null && _operationCommands.IsOperationTool(toolName))
                return IsOperationToolEnabledLocked(toolName);
            return McpToolAccess.IsEnabled(toolName, _settings.Mcp.ToolPermissions);
        }
    }

    /// <summary>
    ///     Persists the user's permission for one bridge/kernel command; the bridge reads it on the
    ///     next request, so the tool appears or disappears in <c>tools/list</c> without a restart.
    /// </summary>
    /// <param name="toolName">The MCP tool name.</param>
    /// <param name="allowed">Whether the AI client may list and call the command.</param>
    public void SetToolPermission(string toolName, bool allowed)
    {
        if (string.IsNullOrWhiteSpace(toolName)) return;

        lock (_sync)
        {
            _settings.Mcp.ToolPermissions[toolName] = allowed;
            _settings.Mcp.ToolProfile = McpToolProfiles.Custom;
            _store.Save(_settings);
        }
    }

    /// <summary>
    ///     Applies a named tool profile and persists it. The custom sentinel changes only the profile
    ///     label and keeps the current individual switches.
    /// </summary>
    /// <param name="profileId">The profile id from <see cref="McpToolProfiles" />.</param>
    /// <returns>Whether the profile id was known.</returns>
    public bool ApplyToolProfile(string profileId)
    {
        if (!McpToolProfiles.TryGet(profileId, out var profile) || profile is null) return false;

        lock (_sync)
        {
            _settings.Mcp.ToolProfile = profile.Id;
            if (!profile.IsCustom)
            {
                var permissions = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (var pair in profile.CreatePermissions()) permissions[pair.Key] = pair.Value;
                _settings.Mcp.ToolPermissions = permissions;
                _settings.Mcp.AllowModifyingCommands = profile.AllowModifyingCommands;
                _settings.Mcp.AllowCodeExecution &= profile.AllowCodeExecution;
            }

            _store.Save(_settings);
        }

        return true;
    }

    /// <summary>
    ///     Persists the two permission switches of the Commands tab. A manual change that makes the
    ///     current preset no longer match turns the profile into <see cref="McpToolProfiles.Custom" />.
    /// </summary>
    /// <param name="allowModifyingCommands">Whether commands that modify the model are allowed.</param>
    /// <param name="allowCodeExecution">Whether arbitrary C# execution (send_code) is allowed.</param>
    public void SetPermissionSwitches(bool allowModifyingCommands, bool allowCodeExecution)
    {
        lock (_sync)
        {
            ApplyPermissionSwitches(allowModifyingCommands, allowCodeExecution);
            _store.Save(_settings);
        }
    }

    /// <summary>
    ///     Persists the bridge settings; a changed port restarts a running listener. Returns false
    ///     when the port is invalid or could not be bound, with the reason in the server's LastError.
    /// </summary>
    public bool ApplySettings(
        int port,
        bool autoStart,
        bool allowModifyingCommands,
        bool allowCodeExecution,
        out string? error)
    {
        error = null;
        if (port < 1 || port > 65535)
        {
            error = "Порт должен быть числом от 1 до 65535.";
            return false;
        }

        var restart = false;
        lock (_sync)
        {
            _settings.Mcp.Port = port;
            _settings.Mcp.AutoStart = autoStart;
            ApplyPermissionSwitches(allowModifyingCommands, allowCodeExecution);
            _store.Save(_settings);
            restart = _server is { IsRunning: true } && _server.Port != port;
        }

        if (restart && Server is { } server)
        {
            DeleteDiscovery(server);
            _portedExecutor?.AcceptRequests(false);
            server.Stop();

            if (TryStart(server, port))
            {
                _portedExecutor?.AcceptRequests(true);
                WriteDiscovery(server);
            }
            else error = server.LastError;
        }

        RaiseChanged();
        return error is null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        var server = Server;
        if (server is not null && _initialized)
        {
            DeleteDiscovery(server);
            server.StateChanged -= OnServerStateChanged;
            server.Dispose();
        }

        if (_targetApplication is not null) _targetApplication.ViewActivated -= OnViewActivated;
        DocumentTarget.Activate(null);
        _skillExecutor?.Dispose();
        _skillExecutor = null;
        _portedExecutor?.Dispose();
        _portedExecutor = null;
        _operationExecutor?.Dispose();
        _operationExecutor = null;
        _operationCommands = null;
        if (_dialogMonitor is not null && _dialogApplication is not null)
        {
            try
            {
                _dialogApplication.DialogBoxShowing -= _dialogMonitor.OnDialogBoxShowing;
            }
            catch (Exception exception)
            {
                _logger.LogDebug(exception, "MCP: не удалось отписаться от DialogBoxShowing.");
            }
        }

        _dialogMonitor = null;
        _dialogApplication = null;
        _skillCatalog.Dispose();
    }

    /// <summary>
    ///     Binds the preferred port or, when another process owns it, the next free one of a small
    ///     range: the discovery file tells the client where the bridge actually listens.
    /// </summary>
    private bool TryStart(McpBridgeServer server, int preferredPort)
    {
        if (server.Start(preferredPort)) return true;

        for (var offset = 1; offset <= 9; offset++)
        {
            var candidate = preferredPort + offset;
            if (candidate > 65535) break;
            if (server.Start(candidate)) return true;
        }

        return false;
    }

    private void WriteDiscovery(McpBridgeServer server)
    {
        try
        {
            var discovery = new BridgeDiscovery(
                server.Port,
                server.SessionToken,
                Process.GetCurrentProcess().Id,
                _revitVersion);

            // Per-session file for a multi-session client; the legacy single file keeps a client of an
            // older version working.
            discovery.SaveSession();
            discovery.Save(BridgeDiscovery.DefaultPath);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MCP: не удалось записать файл обнаружения моста.");
        }
    }

    private void DeleteDiscovery(McpBridgeServer server)
    {
        var discovery = new BridgeDiscovery(
            server.Port,
            server.SessionToken,
            Process.GetCurrentProcess().Id,
            _revitVersion);

        discovery.DeleteSession();
        BridgeDiscovery.DeleteIfOwned(BridgeDiscovery.DefaultPath, server.Port, server.SessionToken);
    }

    private IReadOnlyDictionary<string, bool> SnapshotSkillPermissions()
    {
        lock (_sync)
            return new Dictionary<string, bool>(_settings.Mcp.SkillPermissions, StringComparer.Ordinal);
    }

    private void ApplyPermissionSwitches(bool allowModifyingCommands, bool allowCodeExecution)
    {
        _settings.Mcp.AllowModifyingCommands = allowModifyingCommands;
        _settings.Mcp.AllowCodeExecution = allowCodeExecution;

        // A profile stays selected only while its two global switches still match; flipping one
        // by hand makes the state individual.
        if (McpToolProfiles.TryGet(_settings.Mcp.ToolProfile, out var profile)
            && profile is { IsCustom: false }
            && (profile.AllowModifyingCommands != allowModifyingCommands
                || profile.AllowCodeExecution != allowCodeExecution))
        {
            _settings.Mcp.ToolProfile = McpToolProfiles.Custom;
        }
    }

    private bool IsToolEnabled(string toolName)
    {
        lock (_sync)
        {
            if (_operationCommands is not null && _operationCommands.IsOperationTool(toolName))
                return IsOperationToolEnabledLocked(toolName);
            return McpToolAccess.IsEnabled(toolName, _settings.Mcp.ToolPermissions);
        }
    }

    private bool IsOperationToolEnabled(string toolName)
    {
        lock (_sync) return IsOperationToolEnabledLocked(toolName);
    }

    /// <summary>
    ///     Permission policy for dynamic operation tools. A fresh Audit profile exposes only
    ///     read-only operations; Editing and Power expose writes, but every MCP write still needs
    ///     its rollback preview and single-use approval. A manual checkbox is recorded in
    ///     ToolPermissions and turns the profile into Custom; modifying commands also require the
    ///     global modifying switch.
    /// </summary>
    private bool IsOperationToolEnabledLocked(string toolName)
    {
        if (!OperationHub.Registry.TryGetMcpTool(toolName, out var registration) || registration is null) return false;
        var isWrite = registration.Metadata.Kind == OperationKind.ModelWrite;
        if (_settings.Mcp.ToolPermissions.TryGetValue(registration.McpToolName, out var explicitPermission))
        {
            if (!explicitPermission) return false;
            return !isWrite || _settings.Mcp.AllowModifyingCommands;
        }

        var profile = _settings.Mcp.ToolProfile;
        var allowedByProfile = profile switch
        {
            McpToolProfiles.Audit or McpToolProfiles.Coordination or McpToolProfiles.Documentation => !isWrite,
            McpToolProfiles.Editing or McpToolProfiles.Power => true,
            // Dynamic operations are not present in a Custom map rebuilt from a static preset.
            // Until the user switches one off explicitly, follow the global read/write switch.
            McpToolProfiles.Custom => !isWrite || _settings.Mcp.AllowModifyingCommands,
            _ => false
        };
        return allowedByProfile && (!isWrite || _settings.Mcp.AllowModifyingCommands);
    }

    private bool IsKernelToolEnabled(string kernelCommand)
    {
        lock (_sync) return McpToolAccess.IsKernelCommandEnabled(kernelCommand, _settings.Mcp.ToolPermissions);
    }

    private void OnServerStateChanged(object? sender, EventArgs e) => RaiseChanged();

    private void RaiseChanged()
    {
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "MCP: подписчик изменения состояния моста упал.");
        }
    }
}
