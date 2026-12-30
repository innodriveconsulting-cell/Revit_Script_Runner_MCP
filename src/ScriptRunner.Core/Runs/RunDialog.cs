using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>A dialog Revit tried to show during a run.</summary>
/// <param name="Id">The dialog id.</param>
/// <param name="Message">The dialog message.</param>
/// <param name="AutoAnswer">The answer the runner gave.</param>
/// <param name="RelatedWarning">
/// For dialogs that carry no text of their own (for example Revit's warning dialog): the text of the
/// most recent failure recorded before it, which usually raised it.
/// </param>
public sealed record RunDialog(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("autoAnswer")] string AutoAnswer,
    [property: JsonPropertyName("relatedWarning"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RelatedWarning = null);
