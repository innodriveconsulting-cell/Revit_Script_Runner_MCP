using System.Diagnostics;
using Autodesk.Revit.UI;
using ScriptRunner.Core;
using ScriptRunner.Core.Logging;

namespace ScriptRunner.Addin;

/// <summary>Owns the listener and keeps the ribbon status in step. Main thread only.</summary>
internal sealed class RunnerController(RunnerPaths paths, IRunnerLogger logger, RunnerHost host)
{
    private PushButton? _statusButton;

    public static RunnerController? Current { get; set; }

    public RunnerPaths Paths => paths;

    public void AttachStatusButton(PushButton button)
    {
        _statusButton = button;
        RefreshStatus(error: null);
    }

    public void Start(string? activeDocumentTitle)
    {
        try
        {
            host.Start(activeDocumentTitle);
            RefreshStatus(error: null);
        }
#pragma warning disable CA1031 // A failed start is shown on the ribbon and logged; Revit keeps running.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.Log(RunnerLogLevel.Error, "Listener failed to start: " + ex);
            RefreshStatus(error: ex.Message);
        }
    }

    public void Stop()
    {
        // StopAsync uses ConfigureAwait(false) throughout, so blocking here cannot deadlock the main thread.
        host.StopAsync().GetAwaiter().GetResult();
        RefreshStatus(error: null);
    }

    public void Toggle(string? activeDocumentTitle)
    {
        if (host.IsRunning)
        {
            Stop();
        }
        else
        {
            Start(activeDocumentTitle);
        }
    }

    public void UpdateActiveDocument(string? title)
    {
        try
        {
            host.UpdateActiveDocument(title);
        }
        catch (IOException ex)
        {
            logger.Log(RunnerLogLevel.Warning, "Could not update the session file: " + ex.Message);
        }
    }

    public void OpenLogFolder()
    {
        Directory.CreateDirectory(paths.LogsDirectory);
        using Process? explorer = Process.Start(new ProcessStartInfo("explorer.exe", "\"" + paths.LogsDirectory + "\"") { UseShellExecute = true });
    }

    private void RefreshStatus(string? error)
    {
        if (_statusButton is null)
        {
            return;
        }

        string state = error is not null ? "Error" : host.IsRunning ? "Running" : "Stopped";
        _statusButton.ItemText = "Listener\n" + state;
        _statusButton.ToolTip = "Revit Script Runner " + RunnerInfo.Version + ". Listener: " + state + "."
            + (error is null ? string.Empty : " " + error)
            + " Click to " + (host.IsRunning ? "stop" : "start") + " the listener.";
    }
}
