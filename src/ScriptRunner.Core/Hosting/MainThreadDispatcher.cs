using System.Collections.Concurrent;

namespace ScriptRunner.Core.Hosting;

/// <summary>
/// First-in-first-out queue of jobs for Revit's main thread.
/// THREADING RULE: <see cref="InvokeAsync{TResult}"/> is called on background threads and never
/// touches the Revit API. <see cref="ProcessNext"/> is called only on Revit's main thread (from the
/// ExternalEvent handler), one job per call.
/// </summary>
/// <typeparam name="THost">The object the main thread passes to each job.</typeparam>
public sealed class MainThreadDispatcher<THost> : IMainThreadDispatcher<THost>
{
    private readonly ConcurrentQueue<QueuedJob> _jobs = new();
    private readonly Action _requestMainThread;
    private int _busy;

    /// <summary>Initializes a new instance of the <see cref="MainThreadDispatcher{THost}"/> class.</summary>
    /// <param name="requestMainThread">Asks the host to call <see cref="ProcessNext"/> soon (ExternalEvent.Raise).</param>
    public MainThreadDispatcher(Action requestMainThread)
    {
        ArgumentNullException.ThrowIfNull(requestMainThread);
        _requestMainThread = requestMainThread;
    }

    /// <inheritdoc/>
    public bool IsBusy => Volatile.Read(ref _busy) == 1;

    /// <inheritdoc/>
    public int PendingCount => _jobs.Count(j => j.IsPending);

    /// <inheritdoc/>
    public async Task<TResult> InvokeAsync<TResult>(Func<THost, TResult> work, TimeSpan queueWait, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        var job = new QueuedJob<TResult>(work);
        _jobs.Enqueue(job);
        _requestMainThread();

        using var waitCancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task delay = Task.Delay(queueWait, waitCancel.Token);
        Task finished = await Task.WhenAny(job.Completion, delay).ConfigureAwait(false);
        if (finished != job.Completion && job.TryCancel())
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new QueueWaitTimeoutException(
                "Revit did not become idle within " + queueWait.TotalSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                + " s (a modal dialog or a command may be in progress). Try again when Revit is idle.");
        }

        await waitCancel.CancelAsync().ConfigureAwait(false);

        // The job started before the wait expired: wait for it to finish, however long it runs.
        return await job.Completion.ConfigureAwait(false);
    }

    /// <summary>Runs the next waiting job. Call only on Revit's main thread.</summary>
    /// <param name="host">The host passed to the job.</param>
    /// <returns><see langword="true"/> when a job ran.</returns>
    public bool ProcessNext(THost host)
    {
        bool ran = false;
        while (_jobs.TryDequeue(out QueuedJob? job))
        {
            if (!job.TryStart())
            {
                continue; // Timed out while waiting; the caller already got an error.
            }

            Volatile.Write(ref _busy, 1);
            try
            {
                job.Run(host);
            }
            finally
            {
                Volatile.Write(ref _busy, 0);
            }

            ran = true;
            break;
        }

        if (!_jobs.IsEmpty)
        {
            _requestMainThread();
        }

        return ran;
    }

    private abstract class QueuedJob
    {
        private const int Pending = 0;
        private const int Started = 1;
        private const int Cancelled = 2;
        private int _state;

        public bool IsPending => Volatile.Read(ref _state) == Pending;

        public bool TryStart() => Interlocked.CompareExchange(ref _state, Started, Pending) == Pending;

        public bool TryCancel() => Interlocked.CompareExchange(ref _state, Cancelled, Pending) == Pending;

        public abstract void Run(THost host);
    }

    private sealed class QueuedJob<TResult>(Func<THost, TResult> work) : QueuedJob
    {
        private readonly TaskCompletionSource<TResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<TResult> Completion => _completion.Task;

        public override void Run(THost host)
        {
            try
            {
                _completion.SetResult(work(host));
            }
#pragma warning disable CA1031 // Every failure is handed back to the waiting caller, never thrown into Revit.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _completion.SetException(ex);
            }
        }
    }
}
