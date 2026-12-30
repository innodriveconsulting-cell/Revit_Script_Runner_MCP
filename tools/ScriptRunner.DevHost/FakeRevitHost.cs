using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Runs;
using ScriptRunner.Core.Scripting;

namespace ScriptRunner.DevHost;

/// <summary>Stands in for Revit: two fixed documents; scripts run in real IronPython with no model (doc is None).</summary>
internal sealed class FakeRevitHost(IScriptEngine engine) : IRevitHost
{
    public string EngineName => engine.Name;

    public IReadOnlyList<DocumentInfo> GetOpenDocuments() =>
    [
        new DocumentInfo("DevHost Model", @"C:\dev\DevHost Model.rvt", IsActive: true, IsFamilyDocument: false, IsLinked: false, IsWorkshared: false),
        new DocumentInfo("DevHost Link", @"C:\dev\DevHost Link.rvt", IsActive: false, IsFamilyDocument: false, IsLinked: true, IsWorkshared: false),
    ];

    public UndoTicket RequestUndo() =>
        new(new UndoOutcome(false, "Dev host: there is no Revit model, so nothing can be undone.", null), null);

    public RunResult RunScript(RunRequest request)
    {
        var result = new RunResult { RunId = request.RunId, Engine = engine.Name, Mode = request.ModeName };
        result.Document = new RunDocument("DevHost Model", @"C:\dev\DevHost Model.rvt");
        result.ActiveDocument = "DevHost Model";
        var globals = new Dictionary<string, object?> { ["doc"] = null, ["uidoc"] = null, ["uiapp"] = null, ["app"] = null, ["__revit__"] = null };
        result.Notes.AddRange(request.ScanWarnings);
        ScriptOutcome outcome = engine.Execute(new ScriptRequest(request.Code, request.ScriptName, globals, request.Inputs, request.Limits));
        result.Status = outcome.Stop == ScriptStop.Timeout ? RunStatus.Timeout : outcome.Succeeded ? RunStatus.Success : RunStatus.ScriptError;
        result.Stdout = outcome.Stdout;
        result.Stderr = outcome.Stderr;
        result.Traceback = outcome.Traceback;
        result.Notes.AddRange(outcome.Notes);
        result.Out = new OutSerializer().Serialize(outcome.Out, result.Notes);
        result.Committed = request.Mode == RunMode.Commit && outcome.Succeeded;
        result.Notes.Add("Dev host: no Revit model; doc, uidoc, uiapp and app are None.");
        return result;
    }
}
