using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace ScriptRunner.Core.Policy;

/// <summary>
/// Remembers successful dry runs for <c>requireDryRunBeforeCommit</c>: a commit is allowed only after a
/// successful dry run of the same script text, inputs and document within the window. Thread-safe.
/// </summary>
public sealed class DryRunRegistry
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _successes = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    /// <summary>Initializes a new instance of the <see cref="DryRunRegistry"/> class.</summary>
    /// <param name="clock">The clock (tests pass a fake one).</param>
    public DryRunRegistry(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Gets how long a dry run stays valid.</summary>
    public static TimeSpan Window { get; } = TimeSpan.FromMinutes(30);

    /// <summary>Builds the key for a script, its inputs and its target document.</summary>
    /// <param name="scriptSha256">The script hash.</param>
    /// <param name="inputs">The inputs.</param>
    /// <param name="documentKey">The document path (or title when unsaved).</param>
    /// <returns>The key.</returns>
    public static string Key(string scriptSha256, JsonArray inputs, string documentKey)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return ScriptSourceResolver.Hash(scriptSha256 + "\n" + inputs.ToJsonString() + "\n" + documentKey);
    }

    /// <summary>Records a successful dry run.</summary>
    /// <param name="key">The key.</param>
    public void Record(string key) => _successes[key] = _clock.GetUtcNow();

    /// <summary>Checks for a successful dry run within the window.</summary>
    /// <param name="key">The key.</param>
    /// <returns><see langword="true"/> when one exists.</returns>
    public bool HasRecent(string key) => _successes.TryGetValue(key, out DateTimeOffset when) && _clock.GetUtcNow() - when <= Window;
}
