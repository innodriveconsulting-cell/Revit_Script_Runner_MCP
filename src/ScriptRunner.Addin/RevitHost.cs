using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using ScriptRunner.Addin.Runs;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Addin;

/// <summary>
/// Revit API implementation of <see cref="IRevitHost"/>.
/// THREADING RULE: created and used only inside the ExternalEvent handler, on Revit's main thread.
/// </summary>
internal sealed class RevitHost(UIApplication uiApplication, RevitRunHandler runHandler, UndoService undo) : IRevitHost
{
    public string EngineName => runHandler.EngineName;

    public IReadOnlyList<DocumentInfo> GetOpenDocuments()
    {
        Document? active = uiApplication.ActiveUIDocument?.Document;
        var documents = new List<DocumentInfo>();
        foreach (Document document in uiApplication.Application.Documents)
        {
            RunnerUndoState? runnerUndo = document.IsLinked ? null : undo.Describe(document);
            documents.Add(new DocumentInfo(
                document.Title,
                document.PathName ?? string.Empty,
                active is not null && document.Equals(active),
                document.IsFamilyDocument,
                document.IsLinked,
                document.IsWorkshared,
                document.IsModified,
                LastSaved(document.PathName),
                runnerUndo?.UnsavedCommits ?? 0,
                runnerUndo));
        }

        return documents;
    }

    private static DateTimeOffset? LastSaved(string? path) =>
        !string.IsNullOrEmpty(path) && File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero) : null;

    public RunResult RunScript(RunRequest request) => runHandler.Run(uiApplication, request);

    public UndoTicket RequestUndo() => undo.RequestUndo(uiApplication);
}
