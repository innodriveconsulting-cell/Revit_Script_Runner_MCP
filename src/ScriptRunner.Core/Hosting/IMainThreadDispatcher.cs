namespace ScriptRunner.Core.Hosting;

/// <summary>Hands work from background threads to Revit's main thread.</summary>
/// <typeparam name="THost">The object the main thread passes to each job.</typeparam>
public interface IMainThreadDispatcher<out THost> : IDispatcherStatus
{
    /// <summary>Queues work for the main thread and waits for its result.</summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="work">The work; runs on the main thread.</param>
    /// <param name="queueWait">How long the job may wait before it starts.</param>
    /// <param name="cancellationToken">Cancels waiting (not a job already running).</param>
    /// <returns>The result.</returns>
    /// <exception cref="QueueWaitTimeoutException">The job did not start within <paramref name="queueWait"/>.</exception>
    Task<TResult> InvokeAsync<TResult>(Func<THost, TResult> work, TimeSpan queueWait, CancellationToken cancellationToken);
}
