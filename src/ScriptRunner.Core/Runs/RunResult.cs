using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ScriptRunner.Core.Runs;

/// <summary>The result object returned by <c>run_script</c> (contract in docs/USAGE.md).</summary>
public sealed class RunResult
{
    /// <summary>Gets or sets the run id.</summary>
    [JsonPropertyName("runId")]
    public string RunId { get; set; } = string.Empty;

    /// <summary>Gets or sets the runner version.</summary>
    [JsonPropertyName("runnerVersion")]
    public string RunnerVersion { get; set; } = RunnerInfo.Version;

    /// <summary>Gets or sets the engine name.</summary>
    [JsonPropertyName("engine")]
    public string Engine { get; set; } = string.Empty;

    /// <summary>Gets or sets <c>dry_run</c> or <c>commit</c>.</summary>
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "dry_run";

    /// <summary>Gets or sets the status; see <see cref="RunStatus"/>.</summary>
    [JsonPropertyName("status")]
    public string Status { get; set; } = RunStatus.Success;

    /// <summary>Gets or sets a value indicating whether the changes were kept.</summary>
    [JsonPropertyName("committed")]
    public bool Committed { get; set; }

    /// <summary>Gets or sets the dry run this commit repeated (<c>commit_dry_run</c>), or <see langword="null"/>.</summary>
    [JsonPropertyName("fromDryRun")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FromDryRun { get; set; }

    /// <summary>Gets or sets the run duration in milliseconds.</summary>
    [JsonPropertyName("durationMs")]
    public long DurationMs { get; set; }

    /// <summary>Gets or sets the serialised OUT value.</summary>
    [JsonPropertyName("out")]
    public JsonNode? Out { get; set; }

    /// <summary>Gets or sets the captured standard output.</summary>
    [JsonPropertyName("stdout")]
    public string Stdout { get; set; } = string.Empty;

    /// <summary>Gets or sets the captured standard error.</summary>
    [JsonPropertyName("stderr")]
    public string Stderr { get; set; } = string.Empty;

    /// <summary>Gets or sets the traceback, or <see langword="null"/>.</summary>
    [JsonPropertyName("traceback")]
    public string? Traceback { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether Revit rolled back some of the script's transactions in a
    /// dry run that otherwise finished (status stays success; see <see cref="FailedTransactions"/>).
    /// </summary>
    [JsonPropertyName("partial")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Partial { get; set; }

    /// <summary>Gets the script's transactions that Revit rolled back because of errors.</summary>
    [JsonPropertyName("failedTransactions")]
    public List<FailedTransaction> FailedTransactions { get; } = [];

    /// <summary>Gets the Revit warnings and errors.</summary>
    [JsonPropertyName("warnings")]
    public List<RunWarning> Warnings { get; } = [];

    /// <summary>Gets the dialogs Revit tried to show.</summary>
    [JsonPropertyName("dialogs")]
    public List<RunDialog> Dialogs { get; } = [];

    /// <summary>Gets the changed element ids in the target document.</summary>
    [JsonPropertyName("changes")]
    public RunChanges Changes { get; } = new();

    /// <summary>Gets the change counts per category in the target document, placed elements and types apart.</summary>
    [JsonPropertyName("changeSummaryByCategory")]
    public ChangeSummary ChangeSummaryByCategory { get; } = new();

    /// <summary>Gets notes for the agent (automatic actions, truncation, reasons for rejection).</summary>
    [JsonPropertyName("notes")]
    public List<string> Notes { get; } = [];

    /// <summary>Gets or sets the title of the document active in Revit's window during the run.</summary>
    [JsonPropertyName("activeDocument")]
    public string? ActiveDocument { get; set; }

    /// <summary>Gets or sets the target document.</summary>
    [JsonPropertyName("document")]
    public RunDocument? Document { get; set; }

    /// <summary>Creates a rejected result.</summary>
    /// <param name="runId">The run id.</param>
    /// <param name="mode">The requested mode.</param>
    /// <param name="engine">The engine name.</param>
    /// <param name="reason">Why the run was refused and what to do instead.</param>
    /// <returns>The result.</returns>
    public static RunResult Rejected(string runId, string mode, string engine, string reason)
    {
        var result = new RunResult { RunId = runId, Mode = mode, Engine = engine, Status = RunStatus.Rejected };
        result.Notes.Add(reason);
        return result;
    }
}
