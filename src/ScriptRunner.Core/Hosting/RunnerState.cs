namespace ScriptRunner.Core.Hosting;

/// <summary>
/// Values the add-in publishes from Revit's main thread so <c>ping</c> can report them from the
/// listener thread without waiting for Revit. Thread-safe.
/// </summary>
public sealed class RunnerState
{
    private int _unsavedRunnerCommits;

    /// <summary>Gets or sets the number of runner commits not yet saved, over all open documents.</summary>
    public int UnsavedRunnerCommits
    {
        get => Volatile.Read(ref _unsavedRunnerCommits);
        set => Volatile.Write(ref _unsavedRunnerCommits, value);
    }
}
