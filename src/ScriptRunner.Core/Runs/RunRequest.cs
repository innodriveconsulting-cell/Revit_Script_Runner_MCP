using System.Text.Json.Nodes;
using ScriptRunner.Core.Policy;

namespace ScriptRunner.Core.Runs;

/// <summary>A validated <c>run_script</c> request.</summary>
/// <param name="RunId">The run id.</param>
/// <param name="Code">The script text.</param>
/// <param name="ScriptName">The script name used in tracebacks and the run log.</param>
/// <param name="Inputs">Values exposed to the script as <c>IN</c>.</param>
/// <param name="Mode">Dry run or commit.</param>
/// <param name="TimeoutSeconds">The time limit.</param>
/// <param name="DocumentTitle">The target document title, or <see langword="null"/> for the active document.</param>
/// <param name="MaxMemoryMegabytes">Largest allowed growth of managed memory during the run.</param>
public sealed record RunRequest(
    string RunId,
    string Code,
    string ScriptName,
    JsonArray Inputs,
    RunMode Mode,
    int TimeoutSeconds,
    string? DocumentTitle,
    int MaxMemoryMegabytes = RunRequestParser.DefaultMaxMemoryMegabytes)
{
    /// <summary>Gets the engine limits for this request.</summary>
    public Scripting.ScriptLimits Limits =>
        new(TimeSpan.FromSeconds(TimeoutSeconds), MaxMemoryMegabytes * 1024L * 1024L);

    /// <summary>Gets notes made before running (lowered limits, pre-scan findings), added to the result notes.</summary>
    public IReadOnlyList<string> ScanWarnings { get; init; } = [];

    /// <summary>Gets the SHA-256 of the script text.</summary>
    public string ScriptSha256 { get; init; } = ScriptSourceResolver.Hash(Code);

    /// <summary>Gets the resolved script file path, or <see langword="null"/> for inline code.</summary>
    public string? ScriptPath { get; init; }

    /// <summary>Gets what the matching dry run learnt about deleted elements (commit_dry_run only), keyed by id.</summary>
    public IReadOnlyDictionary<long, KnownElement>? KnownDeleted { get; init; }

    /// <summary>Gets the policy the run handler enforces.</summary>
    public RunPolicy Policy { get; init; } = RunPolicy.Default;

    /// <summary>Gets the mode as sent on the wire.</summary>
    public string ModeName => Mode == RunMode.Commit ? "commit" : "dry_run";
}
