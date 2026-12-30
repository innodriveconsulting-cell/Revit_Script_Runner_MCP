namespace ScriptRunner.Core.Runs;

/// <summary>Whether a run keeps its changes.</summary>
public enum RunMode
{
    /// <summary>Run, report what would change, then roll everything back.</summary>
    DryRun,

    /// <summary>Run and keep the changes if everything succeeded; otherwise roll back.</summary>
    Commit,
}
