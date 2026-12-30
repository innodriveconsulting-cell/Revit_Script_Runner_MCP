using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>A transaction of the script that Revit rolled back because of an error.</summary>
/// <param name="Name">The transaction name the script gave it.</param>
/// <param name="Messages">The error messages Revit reported for it.</param>
public sealed record FailedTransaction(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("messages")] IReadOnlyList<string> Messages);
