using ScriptRunner.Core.Hosting;

namespace ScriptRunner.Core.Tests;

public sealed class MainThreadDispatcherTests
{
    [Fact]
    public async Task RunsJobOnTheMainThread()
    {
        var host = new FakeRevitHost();
        using var main = new FakeMainThread(host);
        IReadOnlyList<DocumentInfo> documents = await main.Dispatcher.InvokeAsync(h => h.GetOpenDocuments(), TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Single(documents);
        Assert.Equal(main.ThreadId, host.MainThreadId);
    }

    [Fact]
    public async Task TimesOutWhenMainThreadStaysBusyAndNeverRunsTheJobLater()
    {
        var host = new FakeRevitHost();
        using var main = new FakeMainThread(host, paused: true);
        int runs = 0;
        await Assert.ThrowsAsync<QueueWaitTimeoutException>(() =>
            main.Dispatcher.InvokeAsync(_ => Interlocked.Increment(ref runs), TimeSpan.FromMilliseconds(200), CancellationToken.None));

        main.Paused = false;
        Assert.False(main.Dispatcher.ProcessNext(host)); // Cancelled job is skipped.
        Assert.Equal(0, runs);
    }

    [Fact]
    public async Task JobExceptionReachesCaller()
    {
        using var main = new FakeMainThread(new FakeRevitHost());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            main.Dispatcher.InvokeAsync<int>(_ => throw new InvalidOperationException("bad"), TimeSpan.FromSeconds(5), CancellationToken.None));
    }

    [Fact]
    public async Task RunsJobsOneAtATimeInOrder()
    {
        using var main = new FakeMainThread(new FakeRevitHost());
        var order = new List<int>();
        int concurrent = 0;
        int maxConcurrent = 0;
        Task[] tasks = Enumerable.Range(0, 10).Select(i => main.Dispatcher.InvokeAsync(
            _ =>
            {
                int now = Interlocked.Increment(ref concurrent);
                maxConcurrent = Math.Max(maxConcurrent, now);
                lock (order)
                {
                    order.Add(i);
                }

                Thread.Sleep(5);
                Interlocked.Decrement(ref concurrent);
                return i;
            },
            TimeSpan.FromSeconds(10),
            CancellationToken.None)).ToArray<Task>();
        await Task.WhenAll(tasks);
        Assert.Equal(1, maxConcurrent);
        Assert.Equal(Enumerable.Range(0, 10), order);
    }

    [Fact]
    public async Task ReportsBusyWhileAJobRuns()
    {
        using var main = new FakeMainThread(new FakeRevitHost());
        using var inside = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task<int> job = main.Dispatcher.InvokeAsync(
            _ =>
            {
                inside.Set();
                release.Wait();
                return 1;
            },
            TimeSpan.FromSeconds(5),
            CancellationToken.None);
        Assert.True(inside.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(main.Dispatcher.IsBusy);
        release.Set();
        await job;
        Assert.False(main.Dispatcher.IsBusy);
    }
}
