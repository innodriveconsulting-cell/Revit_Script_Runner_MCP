using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Hosting;

/// <summary>What <c>undo_last_commit</c> could do on one document, and its unsaved runner commits.</summary>
/// <param name="UndoableCommits">Runner commits that can be undone now, newest first, before any other change blocks them.</param>
/// <param name="LastRunId">The newest runner commit on this document, if any.</param>
/// <param name="BlockedReason">Why the newest commit cannot be undone, or <see langword="null"/>.</param>
/// <param name="UnsavedCommits">Runner commits kept since the document was last saved.</param>
public sealed record RunnerUndoState(
    [property: JsonPropertyName("undoableCommits")] int UndoableCommits,
    [property: JsonPropertyName("lastRunId")] string? LastRunId,
    [property: JsonPropertyName("blockedReason")] string? BlockedReason,
    [property: JsonIgnore] int UnsavedCommits);
