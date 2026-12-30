using System.Collections.Concurrent;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Logging;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Tests;

internal sealed class ListLogger : IRunnerLogger
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public void Log(RunnerLogLevel level, string message, string? runId = null) => Lines.Enqueue(level + " " + message);
}

internal sealed class FakeRevitHost : IRevitHost
{
    public int MainThreadId { get; set; }

    public string EngineName => "FakeEngine 1.0";

    public RunRequest? LastRequest { get; private set; }

    public UndoOutcome? NextUndo { get; set; }

    public string NextStatus { get; set; } = RunStatus.Success;

    public int RunCount { get; private set; }

    public Queue<UndoOutcome> UndoQueue { get; } = new();

    public UndoTicket RequestUndo() =>
        UndoQueue.TryDequeue(out UndoOutcome? queued)
            ? (queued.Undone ? new UndoTicket(null, Task.FromResult(queued)) : new UndoTicket(queued, null))
            : NextUndo is { Undone: true }
            ? new UndoTicket(null, Task.FromResult(NextUndo))
            : new UndoTicket(NextUndo ?? new UndoOutcome(false, "nothing to undo", null), null);

    public RunResult RunScript(RunRequest request)
    {
        MainThreadId = Environment.CurrentManagedThreadId;
        LastRequest = request;
        var result = new RunResult { RunId = request.RunId, Engine = EngineName, Mode = request.ModeName, Stdout = "ran", Status = NextStatus };
        result.Committed = request.Mode == RunMode.Commit && NextStatus == RunStatus.Success;
        result.Document = new RunDocument(request.DocumentTitle ?? "Test Model", @"C:\models\test.rvt");
        RunCount++;
        return result;
    }

    public IReadOnlyList<DocumentInfo> GetOpenDocuments()
    {
        MainThreadId = Environment.CurrentManagedThreadId;
        return [new DocumentInfo("Test Model", @"C:\models\test.rvt", true, false, false, false)];
    }
}

internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "srtest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}

/// <summary>Imitates Revit's main thread: a dedicated thread that runs queued jobs when signalled.</summary>
internal sealed class FakeMainThread : IDisposable
{
    private readonly AutoResetEvent _signal = new(false);
    private readonly Thread _thread;
    private volatile bool _stop;

    public FakeMainThread(IRevitHost host, bool paused = false)
    {
        Paused = paused;
        Dispatcher = new MainThreadDispatcher<IRevitHost>(() => _signal.Set());
        _thread = new Thread(() =>
        {
            while (!_stop)
            {
                _signal.WaitOne(50);
                if (!Paused)
                {
                    Dispatcher.ProcessNext(host);
                }
            }
        })
        { IsBackground = true, Name = "FakeRevitMain" };
        _thread.Start();
    }

    public bool Paused { get; set; }

    public int ThreadId => _thread.ManagedThreadId;

    public MainThreadDispatcher<IRevitHost> Dispatcher { get; }

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
        _signal.Dispose();
    }
}
