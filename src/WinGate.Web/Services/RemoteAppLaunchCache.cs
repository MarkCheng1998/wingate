using System.Collections.Concurrent;

namespace WinGate.Web.Services;

/// <summary>
/// Short-lived, single-use store for the credentials gathered at remote-app
/// launch time. The password must reach guacd, but it must never travel back
/// to the browser (where it would sit in router location.state / history) nor
/// out of the Web API process. The browser only ever holds an opaque id.
///
/// Single-process in-memory store is sufficient here: connect-app is handled
/// by the same Web API instance that issued the id. For multi-instance
/// deployment, swap this for a distributed cache with the same interface.
/// </summary>
public interface IRemoteAppLaunchCache
{
    string Store(RemoteAppCredentials credentials);
    RemoteAppCredentials? Take(string connectionId, string userId);
}

public sealed record RemoteAppCredentials(
    string UserId,
    string Hostname,
    int Port,
    string Username,
    string Password,
    string RemoteAppProgram,
    string RemoteAppDir,
    string RemoteAppArgs,
    // 建档会话 id：connect-app 时用于把网关 connectionId 回写到会话，
    // 使管理员结束会话与网关异常断开都能命中同一条记录。
    Guid? SessionId = null
);

public sealed class RemoteAppLaunchCache : IRemoteAppLaunchCache, IDisposable
{
    private sealed class Entry
    {
        public required RemoteAppCredentials Credentials { get; init; }
        public required DateTime ExpiresAt { get; init; }
    }

    // Credentials are consumed within seconds; 5 minutes is generous headroom.
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    // Hard cap to bound memory under burst/abuse. Oldest entries are evicted first.
    private const int MaxEntries = 512;
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly Timer _cleanupTimer;
    private bool _disposed;

    public RemoteAppLaunchCache()
    {
        // Lazy, self-referencing timer: first tick after CleanupInterval, so it
        // does not fire during DI startup. Callback is reentrant-safe because
        // ConcurrentDictionary.TryRemove tolerates concurrent access.
        _cleanupTimer = new Timer(_ => PurgeExpired(), state: null, CleanupInterval, CleanupInterval);
    }

    public string Store(RemoteAppCredentials credentials)
    {
        var id = Guid.NewGuid().ToString("N");
        _entries[id] = new Entry
        {
            Credentials = credentials,
            ExpiresAt = DateTime.UtcNow.Add(Ttl)
        };

        // Bound memory: purge expired on every write; if still over capacity,
        // evict the oldest entries until we are back under the limit.
        if (_entries.Count > MaxEntries)
        {
            PurgeExpired();
            EvictOldest(_entries.Count - MaxEntries);
        }

        return id;
    }

    /// <summary>
    /// Consume the credentials exactly once. Returns null when the id is
    /// unknown, expired, or belongs to a different user. The entry is removed
    /// in all cases so an id can never be replayed or brute-forced.
    /// </summary>
    public RemoteAppCredentials? Take(string connectionId, string userId)
    {
        if (!_entries.TryRemove(connectionId, out var entry)) return null;
        if (entry.ExpiresAt < DateTime.UtcNow) return null;
        if (!string.Equals(entry.Credentials.UserId, userId, StringComparison.Ordinal)) return null;
        return entry.Credentials;
    }

    private void PurgeExpired()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in _entries)
        {
            if (pair.Value.ExpiresAt < now)
                _entries.TryRemove(pair.Key, out _);
        }
    }

    private void EvictOldest(int count)
    {
        if (count <= 0) return;
        foreach (var pair in _entries.OrderBy(p => p.Value.ExpiresAt).Take(count))
            _entries.TryRemove(pair.Key, out _);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cleanupTimer.Dispose();
        _entries.Clear();
    }
}
