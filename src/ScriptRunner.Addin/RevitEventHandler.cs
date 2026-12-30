using Autodesk.Revit.UI;
using ScriptRunner.Addin.Runs;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Logging;

namespace ScriptRunner.Addin;

/// <summary>
/// ExternalEvent handler: Revit calls <see cref="Execute"/> on its main thread when idle.
/// THREADING RULE: this is the only place queued jobs touch the Revit API.
/// </summary>
internal sealed class RevitEventHandler(MainThreadDispatcher<IRevitHost> dispatcher, RevitRunHandler runHandler, UndoService undo, IRunnerLogger logger) : IExternalEventHandler
{
    public void Execute(UIApplication app)
    {
        try
        {
            dispatcher.ProcessNext(new RevitHost(app, runHandler, undo));
        }
#pragma warning disable CA1031 // Nothing may escape into Revit; job errors are already returned to their caller.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            logger.Log(RunnerLogLevel.Error, "ExternalEvent handler failed: " + ex);
        }
    }

    public string GetName() => "Revit Script Runner";
}
