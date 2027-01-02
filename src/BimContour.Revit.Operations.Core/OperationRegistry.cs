using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace BimContour.Revit.Operations.Core;

/// <summary>Raised when two owners try to claim one operation id or one MCP tool name.</summary>
public sealed class DuplicateOperationException : InvalidOperationException
{
    public DuplicateOperationException(string message) : base(message) { }
}

/// <summary>
///     Lease of one owner's registrations. Disposing an old lease after a hot-reloaded build has
///     already replaced the owner does not remove the newer build's operations.
/// </summary>
public sealed class OperationRegistrationHandle : IDisposable
{
    private OperationRegistry? _owner;
    internal OperationRegistrationHandle(OperationRegistry owner, string ownerName, long generation)
    {
        _owner = owner;
        OwnerName = ownerName;
        Generation = generation;
    }

    internal string OwnerName { get; }
    internal long Generation { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        var owner = Interlocked.Exchange(ref _owner, null);
        owner?.Unregister(this);
    }
}

/// <summary>
///     Thread-safe shared registry of typed operations. A module installs its operations under one
///     stable owner name; registering the same owner again atomically replaces its previous set so
///     a hot-loaded build can register while the old build is still alive. A different owner using
///     an id that is already taken is rejected instead of silently shadowing another module.
/// </summary>
public sealed class OperationRegistry
{
    private readonly object _sync = new();
    private readonly Dictionary<OperationId, Entry> _byId = new();
    private long _generation;

    /// <summary>
    ///     Registers or atomically replaces the operations of <paramref name="owner"/>.
    /// </summary>
    /// <param name="owner">Stable owner name, for example the module name.</param>
    /// <param name="operations">The owner's complete operation set. An empty set removes the owner.</param>
    /// <returns>A lease that removes exactly this generation when disposed.</returns>
    public OperationRegistrationHandle Register(string owner, IEnumerable<OperationRegistration> operations)
    {
        if (string.IsNullOrWhiteSpace(owner)) throw new ArgumentException("An operation owner is required.", nameof(owner));
        if (operations is null) throw new ArgumentNullException(nameof(operations));

        var list = operations.ToList();
        foreach (var registration in list)
        {
            if (registration is null) throw new ArgumentException("An operation registration cannot be null.", nameof(operations));
        }

        var duplicateInSet = list.GroupBy(item => item.Metadata.Id)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateInSet is not null)
            throw new DuplicateOperationException(
                $"Operation id '{duplicateInSet.Key}' is registered more than once for owner '{owner}'.");

        lock (_sync)
        {
            var replaced = new HashSet<OperationId>(
                _byId.Where(pair => pair.Value.Owner == owner).Select(pair => pair.Key));
            foreach (var registration in list)
            {
                var id = registration.Metadata.Id;
                if (_byId.TryGetValue(id, out var existing) && existing.Owner != owner)
                    throw new DuplicateOperationException(
                        $"Operation id '{id}' is already registered by '{existing.Owner}' and cannot be claimed by '{owner}'.");
                if (!replaced.Contains(id) && _byId.ContainsKey(id))
                    throw new DuplicateOperationException($"Operation id '{id}' is already registered.");
            }

            // Check MCP tool-name collisions across the post-registration snapshot. The prefix and
            // canonical alphabet make them unlikely, but two ids with dots/dashes must not alias.
            var candidate = _byId
                .Where(pair => !replaced.Contains(pair.Key))
                .Select(pair => (pair.Key, pair.Value.Registration))
                .Concat(list.Select(item => (item.Metadata.Id, item)))
                .Where(item => item.Item2.ExposedToMcp)
                .ToList();
            var collision = candidate.GroupBy(item => item.Item2.McpToolName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1);
            if (collision is not null)
                throw new DuplicateOperationException(
                    $"Operations map to the same MCP tool name '{collision.Key}': "
                    + string.Join(", ", collision.Select(item => "'" + item.Item1 + "'")) + ".");

            foreach (var id in replaced) _byId.Remove(id);
            var generation = ++_generation;
            foreach (var registration in list)
                _byId[registration.Metadata.Id] = new Entry(owner, generation, registration);
            return new OperationRegistrationHandle(this, owner, generation);
        }
    }

    /// <summary>Removes one registration lease if it is still the current generation.</summary>
    public bool Unregister(OperationRegistrationHandle handle)
    {
        if (handle is null) throw new ArgumentNullException(nameof(handle));
        lock (_sync)
        {
            var ids = _byId.Where(pair => pair.Value.Owner == handle.OwnerName && pair.Value.Generation == handle.Generation)
                .Select(pair => pair.Key).ToList();
            foreach (var id in ids) _byId.Remove(id);
            return ids.Count > 0;
        }
    }

    /// <summary>Looks an operation up by its stable id.</summary>
    public bool TryGet(OperationId id, out OperationRegistration? registration)
    {
        lock (_sync)
        {
            if (_byId.TryGetValue(id, out var entry))
            {
                registration = entry.Registration;
                return true;
            }
        }
        registration = null;
        return false;
    }

    /// <summary>A deterministic snapshot of every registered operation.</summary>
    public IReadOnlyList<OperationRegistration> Snapshot()
    {
        lock (_sync) return _byId.Values.Select(entry => entry.Registration).OrderBy(item => item.Metadata.Id).ToList();
    }

    /// <summary>Operations explicitly opted in to MCP exposure.</summary>
    public IReadOnlyList<OperationRegistration> ExposedToMcp()
        => Snapshot().Where(item => item.ExposedToMcp).ToList();

    /// <summary>Resolves an MCP tool name only to an explicitly exposed operation.</summary>
    public bool TryGetMcpTool(string? toolName, out OperationRegistration? registration)
    {
        registration = null;
        if (string.IsNullOrWhiteSpace(toolName)) return false;
        lock (_sync)
        {
            foreach (var entry in _byId.Values)
            {
                if (!entry.Registration.ExposedToMcp) continue;
                if (!string.Equals(entry.Registration.McpToolName, toolName, StringComparison.OrdinalIgnoreCase)) continue;
                registration = entry.Registration;
                return true;
            }
        }
        return false;
    }

    private sealed class Entry
    {
        public Entry(string owner, long generation, OperationRegistration registration)
        {
            Owner = owner;
            Generation = generation;
            Registration = registration;
        }

        public string Owner { get; }
        public long Generation { get; }
        public OperationRegistration Registration { get; }
    }
}
