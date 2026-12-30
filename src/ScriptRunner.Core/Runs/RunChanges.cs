using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>
/// Changes in the target document (net of the whole run). The lists show at most
/// <c>maxListedChanges</c> elements each, with details; <see cref="Counts"/> always has the totals and
/// the run log's <c>changes_full.json</c> has every id.
/// </summary>
public sealed class RunChanges
{
    /// <summary>Gets the total numbers of added, modified and deleted elements.</summary>
    [JsonPropertyName("counts")]
    public ChangeCounts Counts { get; } = new();

    /// <summary>Gets the listed added elements.</summary>
    [JsonPropertyName("added")]
    public List<ElementDetail> Added { get; } = [];

    /// <summary>Gets the listed modified elements.</summary>
    [JsonPropertyName("modified")]
    public List<ElementDetail> Modified { get; } = [];

    /// <summary>Gets the listed deleted elements.</summary>
    [JsonPropertyName("deleted")]
    public List<ElementDetail> Deleted { get; } = [];

    /// <summary>Gets or sets a value indicating whether any list shows fewer elements than its count.</summary>
    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }

    /// <summary>Gets or sets what is known about deleted elements, kept with a dry run for its commit (not serialised).</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<long, KnownElement>? KnownDeleted { get; set; }

    /// <summary>Gets or sets every changed id, written to the run log only.</summary>
    [JsonIgnore]
    public FullChangeIds? Full { get; set; }
}

/// <summary>Added, modified and deleted totals.</summary>
public sealed class ChangeCounts
{
    /// <summary>Gets or sets the number of added elements.</summary>
    [JsonPropertyName("added")]
    public int Added { get; set; }

    /// <summary>Gets or sets the number of modified elements.</summary>
    [JsonPropertyName("modified")]
    public int Modified { get; set; }

    /// <summary>Gets or sets the number of deleted elements.</summary>
    [JsonPropertyName("deleted")]
    public int Deleted { get; set; }
}

/// <summary>Every changed id of a run, kept in the run log for <c>get_run(full=true)</c>.</summary>
/// <param name="Added">Added ids.</param>
/// <param name="Modified">Modified ids.</param>
/// <param name="Deleted">Deleted ids.</param>
public sealed record FullChangeIds(
    [property: JsonPropertyName("added")] IReadOnlyList<long> Added,
    [property: JsonPropertyName("modified")] IReadOnlyList<long> Modified,
    [property: JsonPropertyName("deleted")] IReadOnlyList<long> Deleted);
