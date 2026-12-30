using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Hosting;

/// <summary>A document open in Revit.</summary>
/// <param name="Title">The document title.</param>
/// <param name="Path">The file path, or empty when never saved.</param>
/// <param name="IsActive">Whether it is the active document.</param>
/// <param name="IsFamilyDocument">Whether it is a family document.</param>
/// <param name="IsLinked">Whether it is loaded as a link.</param>
/// <param name="IsWorkshared">Whether worksharing is enabled.</param>
/// <param name="IsModified">Whether it has changes not yet saved (by anyone).</param>
/// <param name="LastSavedUtc">The file's last write time, or <see langword="null"/> when never saved.</param>
/// <param name="UnsavedRunnerCommits">Runner commits kept since the last save in this session.</param>
/// <param name="RunnerUndo">What <c>undo_last_commit</c> could do here, or <see langword="null"/> for links.</param>
public sealed record DocumentInfo(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("isActive")] bool IsActive,
    [property: JsonPropertyName("isFamilyDocument")] bool IsFamilyDocument,
    [property: JsonPropertyName("isLinked")] bool IsLinked,
    [property: JsonPropertyName("isWorkshared")] bool IsWorkshared,
    [property: JsonPropertyName("isModified")] bool IsModified = false,
    [property: JsonPropertyName("lastSavedUtc")] DateTimeOffset? LastSavedUtc = null,
    [property: JsonPropertyName("unsavedRunnerCommits")] int UnsavedRunnerCommits = 0,
    [property: JsonPropertyName("runnerUndo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RunnerUndoState? RunnerUndo = null);
