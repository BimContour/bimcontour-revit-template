using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace BimContour.Revit.Operations.Core;

/// <summary>Outcome of presenting an approval token to the dispatcher.</summary>
public sealed class OperationApprovalCheck
{
    public OperationApprovalCheck(bool ok, string? code = null, string? message = null, object? state = null)
    {
        Ok = ok;
        Code = code;
        Message = message;
        State = state;
    }

    public bool Ok { get; }
    public string? Code { get; }
    public string? Message { get; }

    /// <summary>Preview ticket stored with a consumed approval token, or null.</summary>
    public object? State { get; }
}

/// <summary>Builds the exact binding an operation approval tokens are tied to.</summary>
public static class OperationApprovalBinding
{
    /// <summary>
    ///     Binds the stable operation id, the canonical input and the active document key. Any
    ///     change to one of them yields a different value and invalidates the token.
    /// </summary>
    public static string For(OperationId id, string canonicalInput, string? documentKey)
        => OperationJson.Sha256(OperationJson.Canonicalize(new JsonObject
        {
            ["operation"] = id.Value,
            ["input"] = canonicalInput ?? "null",
            ["document"] = documentKey
        }));
}

/// <summary>
///     In-memory single-use approval tokens for MCP model-writing operations. A token is random
///     and bound to the canonical input and document of the rollback preview that issued it.
///     Presenting it for another request or document does not consume the original approval;
///     presenting it twice or after the TTL does not execute anything.
/// </summary>
public sealed class OperationApprovalStore
{
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(300);
    private const int MaxEntries = 1000;
    private readonly object _sync = new();
    private readonly Dictionary<string, Entry> _tokens = new(StringComparer.Ordinal);
    private readonly TimeSpan _ttl;
    private readonly Func<DateTime> _clock;

    /// <summary>Creates an approval store.</summary>
    /// <param name="ttl">Token lifetime; <see cref="DefaultTtl"/> when null.</param>
    /// <param name="clock">UTC clock; <see cref="DateTime.UtcNow"/> when null.</param>
    public OperationApprovalStore(TimeSpan? ttl = null, Func<DateTime>? clock = null)
    {
        _ttl = ttl ?? DefaultTtl;
        if (_ttl <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(ttl));
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    public TimeSpan Ttl => _ttl;

    /// <summary>Outstanding unexpired, unused tokens.</summary>
    public int Count
    {
        get
        {
            lock (_sync)
            {
                Purge(_clock());
                return _tokens.Count;
            }
        }
    }

    /// <summary>Issues a random token for one binding.</summary>
    public ApprovalIssue Issue(string binding, object? state = null)
    {
        if (binding is null) throw new ArgumentNullException(nameof(binding));
        var bytes = new byte[16];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
        var text = new StringBuilder("opv_", 4 + 32);
        foreach (var value in bytes) text.Append(value.ToString("x2"));
        var token = text.ToString();

        lock (_sync)
        {
            var now = _clock();
            Purge(now);
            while (_tokens.Count >= MaxEntries)
                _tokens.Remove(_tokens.OrderBy(pair => pair.Value.ExpiresUtc).First().Key);
            var expires = now + _ttl;
            _tokens[token] = new Entry(binding, expires, state);
            return new ApprovalIssue(token, expires);
        }
    }

    /// <summary>Checks the token against the binding and atomically consumes it on success.</summary>
    public OperationApprovalCheck Consume(string? token, string binding)
    {
        if (string.IsNullOrWhiteSpace(token))
            return new OperationApprovalCheck(false, OperationErrorCodes.ApprovalRequired,
                "This model write requires a preview first. Call the same operation with dryRun: true, "
                + "review the result, then repeat it with the approvalToken returned by the preview.");

        lock (_sync)
        {
            var now = _clock();
            if (!_tokens.TryGetValue(token!, out var entry))
                return new OperationApprovalCheck(false, OperationErrorCodes.ApprovalMismatch,
                    "approvalToken is unknown or was already used. Tokens are single-use and do not survive a Revit restart; run the preview again.");

            if (now > entry.ExpiresUtc)
            {
                _tokens.Remove(token!);
                return new OperationApprovalCheck(false, OperationErrorCodes.ApprovalMismatch,
                    "approvalToken expired (valid " + (int)_ttl.TotalSeconds
                    + "s after the preview). Run the preview again to get a new one.");
            }

            if (!string.Equals(entry.Binding, binding, StringComparison.Ordinal))
                return new OperationApprovalCheck(false, OperationErrorCodes.ApprovalMismatch,
                    "approvalToken was issued for a different operation, input or document than this request. Preview this exact request again.");

            _tokens.Remove(token!);
            return new OperationApprovalCheck(true, state: entry.State);
        }
    }

    /// <summary>Non-reversible short fingerprint of a token, safe for audit records.</summary>
    public static string Fingerprint(string token) => OperationJson.Sha256(token).Substring(7, 16);

    private void Purge(DateTime now)
    {
        if (_tokens.Count == 0) return;
        foreach (var token in _tokens.Where(pair => now > pair.Value.ExpiresUtc).Select(pair => pair.Key).ToList())
            _tokens.Remove(token);
    }

    private sealed class Entry
    {
        public Entry(string binding, DateTime expiresUtc, object? state)
        {
            Binding = binding;
            ExpiresUtc = expiresUtc;
            State = state;
        }
        public string Binding { get; }
        public DateTime ExpiresUtc { get; }
        public object? State { get; }
    }
}

/// <summary>A freshly issued approval token and its expiry.</summary>
public sealed class ApprovalIssue
{
    public ApprovalIssue(string token, DateTime expiresUtc)
    {
        Token = token;
        ExpiresUtc = expiresUtc;
    }
    public string Token { get; }
    public DateTime ExpiresUtc { get; }
}
