namespace ScriptRunner.Core.Hosting;

/// <summary>Read-only state of the main-thread dispatcher, safe to read from any thread.</summary>
public interface IDispatcherStatus
{
    /// <summary>Gets a value indicating whether a job is running on Revit's main thread now.</summary>
    bool IsBusy { get; }

    /// <summary>Gets the number of jobs waiting.</summary>
    int PendingCount { get; }
}
