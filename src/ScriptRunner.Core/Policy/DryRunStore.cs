using System.Text.Json.Nodes;

namespace ScriptRunner.Core.Policy;

/// <summary>
/// Keeps the request of each recent successful dry run in memory, keyed by run id, so
/// <c>commit_dry_run</c> can commit exactly what was checked without the agent sending the script
/// again (docs/ARCHITECTURE.md). Entries expire with <see cref="DryRunRegistry.Window"/> and at most
/// <see cref="Capacity"/> are kept (oldest dropped first). Nothing is written to disk; a restart
/// empties the store. Thread-safe.
/// </summary>
public sealed class DryRunStore
{
    /// <summary>The most dry runs kept at once.</summary>
    public const int Capacity = 20;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, StoredDryRun> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    /// <summary>Initializes a new instance of the <see cref="DryRunStore"/> class.</summary>
    /// <param name="clock">The clock (tests pass a fake one).</param>
    public DryRunStore(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Gets the number of entries currently kept (expired ones included until the next call).</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>Remembers a successful dry run.</summary>
    /// <param name="runId">The dry run's id.</param>
    /// <param name="parameters">The request parameters; a copy without <c>auth</c> is kept.</param>
    /// <param name="scriptSha256">The SHA-256 of the script text that ran.</param>
    /// <param name="documentTitle">The title of the document the dry run targeted.</param>
    /// <param name="knownDeleted">What the dry run learnt about the elements it deleted.</param>
    public void Record(string runId, JsonObject parameters, string scriptSha256, string documentTitle, IReadOnlyDictionary<long, Runs.KnownElement>? knownDeleted = null)
    {
        ArgumentNullException.ThrowIfNull(runId);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(scriptSha256);
        ArgumentNullException.ThrowIfNull(documentTitle);
        var copy = (JsonObject)parameters.DeepClone();
        copy.Remove("auth");
        lock (_gate)
        {
            RemoveExpired();
            while (_entries.Count >= Capacity)
            {
                string oldest = _entries.MinBy(e => e.Value.RecordedUtc).Key;
                _entries.Remove(oldest);
            }

            _entries[runId] = new StoredDryRun(runId, copy, scriptSha256, documentTitle, _clock.GetUtcNow())
            {
                KnownDeleted = knownDeleted,
            };
        }
    }

    /// <summary>Finds a dry run that is still within the window.</summary>
    /// <param name="runId">The dry run's id.</param>
    /// <param name="entry">The entry, when found.</param>
    /// <returns><see langword="true"/> when found and not expired.</returns>
    public bool TryGet(string runId, out StoredDryRun? entry)
    {
        lock (_gate)
        {
            RemoveExpired();
            if (!_entries.TryGetValue(runId, out StoredDryRun? value))
            {
                entry = null;
                return false;
            }

            entry = value with { Parameters = (JsonObject)value.Parameters.DeepClone() };
            return true;
        }
    }

    /// <summary>Forgets a dry run (after it was committed).</summary>
    /// <param name="runId">The dry run's id.</param>
    public void Remove(string runId)
    {
        lock (_gate)
        {
            _entries.Remove(runId);
        }
    }

    private void RemoveExpired()
    {
        DateTimeOffset now = _clock.GetUtcNow();
        foreach (string key in _entries.Where(e => now - e.Value.RecordedUtc > DryRunRegistry.Window).Select(e => e.Key).ToList())
        {
            _entries.Remove(key);
        }
    }
}

/// <summary>A dry run kept for <c>commit_dry_run</c>.</summary>
/// <param name="RunId">The dry run's id.</param>
/// <param name="Parameters">The request parameters (no token).</param>
/// <param name="ScriptSha256">The SHA-256 of the script text that ran.</param>
/// <param name="DocumentTitle">The title of the target document.</param>
/// <param name="RecordedUtc">When the dry run finished.</param>
public sealed record StoredDryRun(string RunId, JsonObject Parameters, string ScriptSha256, string DocumentTitle, DateTimeOffset RecordedUtc)
{
    /// <summary>Gets what the dry run learnt about the elements it deleted.</summary>
    public IReadOnlyDictionary<long, Runs.KnownElement>? KnownDeleted { get; init; }
}
