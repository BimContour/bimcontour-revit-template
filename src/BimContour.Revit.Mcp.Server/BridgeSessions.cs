using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Server;

/// <summary>One live Revit bridge session discovered on this machine.</summary>
internal sealed class BridgeSession
{
    public BridgeSession(BridgeDiscovery discovery)
    {
        Discovery = discovery;
        Client = new BridgeClient(discovery.Port, discovery.Token);
        IsAlive = IsRevitProcessAlive(discovery.ProcessId);
    }

    /// <summary>The published discovery record.</summary>
    public BridgeDiscovery Discovery { get; }

    /// <summary>A client bound to this session's port and token.</summary>
    public BridgeClient Client { get; }

    /// <summary>The stable session id.</summary>
    public string Id => Discovery.InstanceId;

    /// <summary>Whether the owning Revit process is still running.</summary>
    public bool IsAlive { get; }

    private static bool IsRevitProcessAlive(int processId)
    {
        if (processId <= 0) return false;

        try
        {
            using var process = Process.GetProcessById(processId);
            return process.ProcessName.StartsWith("Revit", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}

/// <summary>
///     The sessions the stdio server can talk to. Every running Revit publishes its own discovery
///     record, so several models in several Revit windows are reachable from one AI conversation: the
///     agent lists them and selects the target; the selection is server-side state.
/// </summary>
internal sealed class BridgeSessionCatalog
{
    private readonly object _gate = new();
    private readonly BridgeClient? _explicitBridge;
    private readonly string? _initialSelection;
    private readonly BridgeClient? _legacyBridge;

    private List<BridgeSession> _sessions = new();
    private BridgeSession? _selected;
    private bool _legacyActive;

    /// <summary>Creates the catalogue and resolves the initial selection.</summary>
    /// <param name="explicitBridge">A client pinned by an explicit <c>--port</c>, or null.</param>
    /// <param name="initialSelection">A session id / pid / <c>latest</c> from <c>--bridge</c>, or null.</param>
    public BridgeSessionCatalog(BridgeClient? explicitBridge, string? initialSelection = null)
    {
        _explicitBridge = explicitBridge;
        _initialSelection = initialSelection;
        _legacyBridge = explicitBridge is null ? LegacyClient() : null;
        Refresh();
    }

    /// <summary>Whether the server was started with an explicit port, which disables selection.</summary>
    public bool IsExplicit => _explicitBridge is not null;

    /// <summary>The id of the selected session, or <c>explicit</c> for a pinned client.</summary>
    public string? SelectedId => _explicitBridge is not null ? "explicit" : _selected?.Id;

    /// <summary>The client the tool calls go to, or null when a session must be selected first.</summary>
    public BridgeClient? Selected => _explicitBridge ?? _selected?.Client ?? (_legacyActive ? _legacyBridge : null);

    /// <summary>A snapshot of the discovered sessions, alive first.</summary>
    public IReadOnlyList<BridgeSession> Sessions
    {
        get
        {
            lock (_gate) return _sessions.ToList();
        }
    }

    /// <summary>Reloads the discovery folder and keeps the selection when it is still alive.</summary>
    public void Refresh()
    {
        lock (_gate)
        {
            _sessions = BridgeDiscovery.LoadSessions()
                .Select(discovery => new BridgeSession(discovery))
                .OrderByDescending(session => session.IsAlive)
                .ThenByDescending(session => session.Discovery.StartedAt)
                .ToList();

            if (_selected is not null)
                _selected = _sessions.FirstOrDefault(session => session.Id == _selected.Id && session.IsAlive);

            if (_explicitBridge is null && _selected is null && !string.IsNullOrWhiteSpace(_initialSelection))
                TrySelectCore(_initialSelection!);

            if (_explicitBridge is null && _selected is null)
            {
                var alive = _sessions.Where(session => session.IsAlive).ToList();
                if (alive.Count == 1) _selected = alive[0];
            }

            // The single legacy file is used only while no session file exists at all: otherwise it
            // belongs to whichever Revit started last and would silently target the wrong model.
            _legacyActive = _explicitBridge is null
                            && _selected is null
                            && _sessions.Count == 0
                            && _legacyBridge is not null;
        }
    }

    /// <summary>Selects a session by id, pid or <c>latest</c>.</summary>
    /// <param name="selector">The session id, the Revit pid or <c>latest</c>.</param>
    /// <param name="error">Why the selection failed, when it did.</param>
    public bool TrySelect(string? selector, out string? error)
    {
        lock (_gate)
        {
            if (_explicitBridge is not null)
            {
                error = "The server was started with an explicit --port: session selection is disabled.";
                return false;
            }

            if (TrySelectCore(selector))
            {
                error = null;
                return true;
            }

            var known = _sessions.Count == 0
                ? "none"
                : string.Join(", ", _sessions.Select(session => session.Id));
            error = $"Session '{selector}' was not found or its Revit process is gone. Known sessions: {known}.";
            return false;
        }
    }

    private bool TrySelectCore(string? selector)
    {
        if (string.IsNullOrWhiteSpace(selector)) return false;

        var value = selector!.Trim();
        BridgeSession? match;

        if (string.Equals(value, "latest", StringComparison.OrdinalIgnoreCase))
        {
            match = _sessions.FirstOrDefault(session => session.IsAlive);
        }
        else
        {
            match = _sessions.FirstOrDefault(session => string.Equals(session.Id, value, StringComparison.OrdinalIgnoreCase))
                    ?? _sessions.FirstOrDefault(session =>
                        string.Equals(session.Discovery.ProcessId.ToString(), value, StringComparison.Ordinal));
        }

        if (match is null || !match.IsAlive) return false;

        _selected = match;
        _legacyActive = false;
        return true;
    }

    private static BridgeClient? LegacyClient()
    {
        var legacy = BridgeDiscovery.TryLoad(BridgeDiscovery.DefaultPath);
        return legacy is null ? null : new BridgeClient(legacy.Port, legacy.Token);
    }
}
