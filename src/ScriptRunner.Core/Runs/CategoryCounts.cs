using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>Added, modified and deleted counts for one category.</summary>
public sealed class CategoryCounts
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
