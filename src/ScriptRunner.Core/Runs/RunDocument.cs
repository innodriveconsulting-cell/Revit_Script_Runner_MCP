using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>The document a run targeted.</summary>
/// <param name="Title">The title.</param>
/// <param name="Path">The file path.</param>
public sealed record RunDocument(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("path")] string Path);
