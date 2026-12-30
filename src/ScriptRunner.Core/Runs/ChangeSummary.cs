using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>Change counts per category, placed elements and types apart.</summary>
public sealed class ChangeSummary
{
    /// <summary>Gets counts of placed elements per category.</summary>
    [JsonPropertyName("instances")]
    public SortedDictionary<string, CategoryCounts> Instances { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets counts of types and definitions (element types, families, family types) per category.</summary>
    [JsonPropertyName("types")]
    public SortedDictionary<string, CategoryCounts> Types { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the number of Revit-internal elements left out (center lines, graphics styles).</summary>
    [JsonPropertyName("ignored")]
    public int Ignored { get; set; }
}

/// <summary>What is known about an element, kept from a dry run for the matching commit.</summary>
/// <param name="Category">The category, if known.</param>
/// <param name="Role">How it is counted.</param>
/// <param name="Detail">The listed detail, if it was described.</param>
public sealed record KnownElement(string? Category, ElementRole Role, ElementDetail? Detail);
