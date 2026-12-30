namespace ScriptRunner.Core.Policy;

/// <summary>The parts of the configuration that the run handler enforces after resolving the document.</summary>
/// <param name="BlockedDocumentTitlePatterns">Documents that may only be dry-run.</param>
/// <param name="RequireDryRunBeforeCommit">Whether a commit needs a matching recent dry run.</param>
/// <param name="MaxChangedElements">The most elements a commit may change.</param>
/// <param name="DialogAutoAnswers">Known-safe answers per dialog id.</param>
public sealed record RunPolicy(
    IReadOnlyList<string> BlockedDocumentTitlePatterns,
    bool RequireDryRunBeforeCommit,
    int MaxChangedElements,
    IReadOnlyDictionary<string, int> DialogAutoAnswers)
{
    /// <summary>Gets the most elements listed per change kind in a result.</summary>
    public int MaxListedChanges { get; init; } = Runs.ChangeCollector.DefaultMaxListed;

    /// <summary>Gets the policy that corresponds to default configuration.</summary>
    public static RunPolicy Default { get; } = From(new RunnerConfig());

    /// <summary>Creates the policy from a configuration.</summary>
    /// <param name="config">The configuration.</param>
    /// <returns>The policy.</returns>
    public static RunPolicy From(RunnerConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return new RunPolicy(config.BlockedDocumentTitlePatterns, config.RequireDryRunBeforeCommit, config.MaxChangedElements, config.DialogAutoAnswers)
        {
            MaxListedChanges = config.MaxListedChanges,
        };
    }
}
