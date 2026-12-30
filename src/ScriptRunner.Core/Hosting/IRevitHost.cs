using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Hosting;

/// <summary>
/// Revit operations available to queued jobs. Implemented by the add-in over the Revit API and by
/// fakes in tests. Only call members from inside a job running on Revit's main thread.
/// </summary>
public interface IRevitHost
{
    /// <summary>Lists the documents open in this Revit session.</summary>
    /// <returns>The documents.</returns>
    IReadOnlyList<DocumentInfo> GetOpenDocuments();

    /// <summary>Gets the script engine name, for example <c>IronPython 3.4.2</c>.</summary>
    string EngineName { get; }

    /// <summary>Runs a script inside a transaction group and returns the full result.</summary>
    /// <param name="request">The validated request.</param>
    /// <returns>The result; script and Revit errors are reported in it, not thrown.</returns>
    RunResult RunScript(RunRequest request);

    /// <summary>
    /// Checks that the active document's last change is a commit by this runner and, if so, posts
    /// Revit's Undo command. Revit runs the command after the handler returns; the ticket's
    /// confirmation completes when Revit reports the undo.
    /// </summary>
    /// <returns>The refusal, or the confirmation to wait for.</returns>
    UndoTicket RequestUndo();
}
