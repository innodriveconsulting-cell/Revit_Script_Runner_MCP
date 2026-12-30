using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>What a changed element is, so the agent can judge a result without another read.</summary>
/// <param name="Id">The element id.</param>
/// <param name="Name">The element name, when it has one.</param>
/// <param name="Category">The category (for a family: its family category).</param>
/// <param name="ClassName">The Revit API class, for example <c>Pipe</c>, <c>FamilySymbol</c>, <c>Family</c>.</param>
/// <param name="TypeName">The name of the element's type, for instances.</param>
/// <param name="FamilyName">The family name, for family types and their instances.</param>
/// <param name="IsType">Whether the element is a type or definition rather than a placed instance.</param>
public sealed record ElementDetail(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name = null,
    [property: JsonPropertyName("category"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Category = null,
    [property: JsonPropertyName("class"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClassName = null,
    [property: JsonPropertyName("typeName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TypeName = null,
    [property: JsonPropertyName("familyName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FamilyName = null,
    [property: JsonPropertyName("isType")] bool IsType = false);
