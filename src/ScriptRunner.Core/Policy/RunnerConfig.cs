using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Policy;

/// <summary>
/// Safety settings from <c>%LOCALAPPDATA%\RevitScriptRunner\config.json</c>
/// (docs/CONFIGURATION.md). A missing file means these defaults.
/// </summary>
public sealed record RunnerConfig
{
    /// <summary>Gets a value indicating whether scripts may be sent as text (<c>code</c>).</summary>
    [JsonPropertyName("allowInlineCode")]
    public bool AllowInlineCode { get; init; } = true;

    /// <summary>Gets the folders from which scripts may be run by <c>path</c>. Empty: no path scripts.</summary>
    [JsonPropertyName("allowedScriptFolders")]
    public IReadOnlyList<string> AllowedScriptFolders { get; init; } = [];

    /// <summary>Gets title patterns (<c>*</c>, <c>?</c>) of documents that may be dry-run but never committed.</summary>
    [JsonPropertyName("blockedDocumentTitlePatterns")]
    public IReadOnlyList<string> BlockedDocumentTitlePatterns { get; init; } = [];

    /// <summary>Gets the largest accepted <c>timeout_s</c>.</summary>
    [JsonPropertyName("maxRunSeconds")]
    public int MaxRunSeconds { get; init; } = 300;

    /// <summary>Gets how long a request may wait for Revit to become idle.</summary>
    [JsonPropertyName("queueWaitSeconds")]
    public int QueueWaitSeconds { get; init; } = 60;

    /// <summary>Gets a value indicating whether a commit needs a matching successful dry run in the last 30 minutes.</summary>
    [JsonPropertyName("requireDryRunBeforeCommit")]
    public bool RequireDryRunBeforeCommit { get; init; }

    /// <summary>Gets the most elements a commit may add, modify and delete in total.</summary>
    [JsonPropertyName("maxChangedElements")]
    public int MaxChangedElements { get; init; } = 5000;

    /// <summary>Gets the most elements listed (with details) per change kind in a result; the run log keeps every id.</summary>
    [JsonPropertyName("maxListedChanges")]
    public int MaxListedChanges { get; init; } = Runs.ChangeCollector.DefaultMaxListed;

    /// <summary>Gets the largest accepted growth of managed memory per run, in megabytes.</summary>
    [JsonPropertyName("maxMemoryGrowthMb")]
    public int MaxMemoryGrowthMb { get; init; } = 2048;

    /// <summary>Gets known-safe answers per Revit dialog id (for example 1 = OK, 2 = Cancel, 6 = Yes, 7 = No, 8 = Close).</summary>
    [JsonPropertyName("dialogAutoAnswers")]
    public IReadOnlyDictionary<string, int> DialogAutoAnswers { get; init; } = new Dictionary<string, int>();
}
