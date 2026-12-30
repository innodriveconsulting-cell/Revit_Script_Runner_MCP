using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using ScriptRunner.Addin.Commands;
using ScriptRunner.Addin.Runs;
using ScriptRunner.Core;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Logging;
using ScriptRunner.Core.Policy;
using ScriptRunner.Python;

namespace ScriptRunner.Addin;

/// <summary>
/// Revit entry point. Creates the single ExternalEvent (on the main thread, as the API requires),
/// starts the pipe listener and builds the ribbon panel.
/// </summary>
public sealed class App : IExternalApplication
{
    private const string PanelName = "Script Runner";
    private RunnerController? _controller;
    private FileRunnerLogger? _logger;
    private UndoService? _undo;

    /// <inheritdoc/>
    public Result OnStartup(UIControlledApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        RunnerPaths paths = RunnerPaths.FromEnvironment();
        _logger = new FileRunnerLogger(paths.LogsDirectory);
        try
        {
            // Scripts can import Revit API namespaces without clr.AddReference.
            var engine = new IronPythonEngine([typeof(Autodesk.Revit.DB.Document).Assembly, typeof(UIApplication).Assembly]);
            var state = new RunnerState();
            _undo = new UndoService(state);
            application.ControlledApplication.DocumentChanged += _undo.OnDocumentChanged;
            application.ControlledApplication.DocumentSaved += _undo.OnDocumentSaved;
            application.ControlledApplication.DocumentSavedAs += _undo.OnDocumentSavedAs;
            var runHandler = new RevitRunHandler(engine, _logger, _undo, new DryRunRegistry());

            var eventSlot = new ExternalEventSlot();
            var dispatcher = new MainThreadDispatcher<IRevitHost>(eventSlot.Raise);
            eventSlot.Event = ExternalEvent.Create(new RevitEventHandler(dispatcher, runHandler, _undo, _logger));

            string revitVersion = application.ControlledApplication.VersionNumber;
            var host = new RunnerHost(paths, Environment.ProcessId, revitVersion, dispatcher, _logger, engine.Name, state);
            _controller = new RunnerController(paths, _logger, host);
            RunnerController.Current = _controller;

            BuildRibbon(application, _controller);
            application.ViewActivated += OnViewActivated;
            _controller.Start(activeDocumentTitle: null);
            _logger.Log(RunnerLogLevel.Info, "Add-in " + RunnerInfo.Version + " loaded in Revit " + revitVersion + ".");
            return Result.Succeeded;
        }
#pragma warning disable CA1031 // Report any start-up failure to Revit with context instead of crashing it.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger.Log(RunnerLogLevel.Error, "Start-up failed: " + ex);
            return Result.Failed;
        }
    }

    /// <inheritdoc/>
    public Result OnShutdown(UIControlledApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        application.ViewActivated -= OnViewActivated;
        if (_undo is not null)
        {
            application.ControlledApplication.DocumentChanged -= _undo.OnDocumentChanged;
            application.ControlledApplication.DocumentSaved -= _undo.OnDocumentSaved;
            application.ControlledApplication.DocumentSavedAs -= _undo.OnDocumentSavedAs;
        }
        try
        {
            _controller?.Stop();
            RunnerController.Current = null;
            return Result.Succeeded;
        }
#pragma warning disable CA1031 // Shutdown must not throw into Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger?.Log(RunnerLogLevel.Error, "Shutdown failed: " + ex);
            return Result.Failed;
        }
    }

    private static void BuildRibbon(UIControlledApplication application, RunnerController controller)
    {
        RibbonPanel panel = application.CreateRibbonPanel(PanelName);
        string assembly = typeof(App).Assembly.Location;

        var toggle = new PushButtonData("ScriptRunner.Toggle", "Listener", assembly, typeof(ToggleListenerCommand).FullName)
        {
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
        };
        var logs = new PushButtonData("ScriptRunner.Logs", "Open\nLogs", assembly, typeof(OpenLogFolderCommand).FullName)
        {
            AvailabilityClassName = typeof(AlwaysAvailable).FullName,
            ToolTip = "Open the Revit Script Runner log folder.",
        };

        controller.AttachStatusButton((PushButton)panel.AddItem(toggle));
        panel.AddItem(logs);
    }

    private void OnViewActivated(object? sender, ViewActivatedEventArgs e) =>
        _controller?.UpdateActiveDocument(e.Document?.Title);

    /// <summary>Lets the dispatcher raise an ExternalEvent that is created after it.</summary>
    private sealed class ExternalEventSlot
    {
        public ExternalEvent? Event { get; set; }

        public void Raise() => Event?.Raise();
    }
}
