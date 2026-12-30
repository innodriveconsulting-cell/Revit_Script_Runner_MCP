using ScriptRunner.Core;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Logging;
using ScriptRunner.DevHost;
using ScriptRunner.Python;

// The process's own thread acts as Revit's main thread: it waits for a signal (the stand-in for
// ExternalEvent.Raise) and runs one queued job per signal, exactly like the add-in's handler.
RunnerPaths paths = RunnerPaths.FromEnvironment();
using var signal = new AutoResetEvent(false);
var dispatcher = new MainThreadDispatcher<IRevitHost>(() => signal.Set());
var logger = new FileRunnerLogger(paths.LogsDirectory);
var engine = new IronPythonEngine([]);
await using var host = new RunnerHost(paths, Environment.ProcessId, "DevHost", dispatcher, logger, engine.Name);

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

host.Start("DevHost Model");
Console.WriteLine("Revit Script Runner dev host " + RunnerInfo.Version + " (pid " + Environment.ProcessId + ").");
Console.WriteLine("Session file: " + host.SessionFilePath);
Console.WriteLine("Press Ctrl+C to stop.");

var fakeRevit = new FakeRevitHost(engine);
while (!stop.IsCancellationRequested)
{
    if (signal.WaitOne(TimeSpan.FromMilliseconds(200)))
    {
        dispatcher.ProcessNext(fakeRevit);
    }
}

await host.StopAsync().ConfigureAwait(false);
Console.WriteLine("Stopped; session file removed.");
