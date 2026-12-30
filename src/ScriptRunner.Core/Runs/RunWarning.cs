using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>A Revit failure message recorded during a run.</summary>
/// <param name="Severity"><c>Warning</c> or <c>Error</c>.</param>
/// <param name="Message">The failure description.</param>
/// <param name="ElementIds">The failing and additional element ids.</param>
/// <param name="DocumentTitle">The document the failure came from (a family opened by the script, for example).</param>
/// <param name="Transaction">The transaction that raised it.</param>
public sealed record RunWarning(
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("elementIds")] IReadOnlyList<long> ElementIds,
    [property: JsonPropertyName("documentTitle"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DocumentTitle = null,
    [property: JsonPropertyName("transaction"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Transaction = null);
