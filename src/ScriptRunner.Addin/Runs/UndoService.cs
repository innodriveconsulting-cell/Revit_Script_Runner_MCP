using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using ScriptRunner.Core.Hosting;

namespace ScriptRunner.Addin.Runs;

/// <summary>
/// Supports <c>undo_last_commit</c> (docs/ARCHITECTURE.md). Listens to every DocumentChanged
/// event for the whole session and counts changes per document. Each kept commit is pushed on that
/// document's stack with the change count at that moment; a commit is undoable while no other change
/// came after it (its count equals the document's current count). A posted Undo is confirmed by the
/// TransactionUndone event that names the run's transaction group; that event is not counted, so the
/// commit below it becomes undoable in turn. Changes made during a run are not counted, so a dry run
/// does not end the undo window. Also counts kept commits not yet saved, per document.
/// THREADING RULE: all members are called on Revit's main thread.
/// </summary>
internal sealed class UndoService(RunnerState? state = null)
{
    private readonly Dictionary<string, long> _changes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Commit>> _commits = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _unsaved = new(StringComparer.Ordinal);
    private bool _inRun;
    private PendingUndo? _pending;

    public static string DocumentKey(Document document) =>
        string.IsNullOrEmpty(document.PathName) ? document.Title : document.PathName;

    public void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        Document document = e.GetDocument();
        string key = DocumentKey(document);
        if (_pending is not null && string.Equals(_pending.DocumentKey, key, StringComparison.Ordinal)
            && e.Operation == UndoOperation.TransactionUndone)
        {
            PendingUndo pending = _pending;
            _pending = null;
            IList<string> names = e.GetTransactionNames();
            if (names.Contains(pending.GroupName))
            {
                List<Commit> stack = Stack(key);
                stack.RemoveAll(c => string.Equals(c.RunId, pending.RunId, StringComparison.Ordinal));
                _unsaved[key] = Math.Max(0, _unsaved.GetValueOrDefault(key) - 1);
                PublishUnsaved();
                pending.Completion.TrySetResult(new UndoOutcome(true, "Revit undid '" + pending.GroupName + "' in '" + document.Title + "'.", pending.RunId));

                // Not counted: the commit below the undone one stays undoable.
                return;
            }

            pending.Completion.TrySetResult(new UndoOutcome(false, "Revit undid a different operation (" + string.Join(", ", names)
                + "), not the runner's commit. Check the model and use Redo in Revit if needed.", pending.RunId));
        }

        if (!_inRun)
        {
            _changes[key] = _changes.GetValueOrDefault(key) + 1;
        }
    }

    public void OnDocumentSaved(object? sender, DocumentSavedEventArgs e) => MarkSaved(e.Document);

    public void OnDocumentSavedAs(object? sender, DocumentSavedAsEventArgs e) => MarkSaved(e.Document);

    public void BeginRun() => _inRun = true;

    /// <summary>Ends a run; when its changes were kept, they are pushed on the document's undo stack.</summary>
    public void EndRun(Document? keptDocument, string runId, string groupName)
    {
        _inRun = false;
        if (keptDocument is not null)
        {
            string key = DocumentKey(keptDocument);
            Stack(key).Add(new Commit(keptDocument.Title, runId, groupName, _changes.GetValueOrDefault(key)));
            _unsaved[key] = _unsaved.GetValueOrDefault(key) + 1;
            PublishUnsaved();
        }
    }

    /// <summary>Describes a document's runner undo state and unsaved runner commits.</summary>
    public RunnerUndoState Describe(Document document)
    {
        string key = DocumentKey(document);
        List<Commit> stack = Stack(key);
        int undoable = Undoable(key);
        string? blocked = null;
        if (stack.Count > 0 && undoable == 0)
        {
            blocked = "The document changed after run " + stack[^1].RunId + " (by the user or another tool), so Revit's Undo would undo that "
                + "change first.";
        }

        return new RunnerUndoState(undoable, stack.Count > 0 ? stack[^1].RunId : null, blocked, _unsaved.GetValueOrDefault(key));
    }

    public UndoTicket RequestUndo(UIApplication uiApplication)
    {
        Document? active = uiApplication.ActiveUIDocument?.Document;
        if (_pending is not null)
        {
            return Refuse("An earlier undo of run " + _pending.RunId + " is still waiting for Revit to run it. Posting another could undo "
                + "two operations, so it is refused. If Revit has not undone it, ask the user to use Undo in Revit; the runner records it "
                + "either way.", _pending.RunId);
        }

        string? activeKey = active is null ? null : DocumentKey(active);
        if (activeKey is null || Undoable(activeKey) == 0)
        {
            string? elsewhere = _commits.Where(d => !string.Equals(d.Key, activeKey, StringComparison.Ordinal) && Undoable(d.Key) > 0)
                .Select(d => d.Value[^1].Title).FirstOrDefault();
            if (elsewhere is not null)
            {
                return Refuse("Revit's Undo acts on the active document. The runner's last undoable commit is in '" + elsewhere
                    + "': ask the user to make it the active document, then try again.", null);
            }

            if (activeKey is not null && Stack(activeKey).Count > 0)
            {
                Commit last = Stack(activeKey)[^1];
                return Refuse("'" + last.Title + "' changed after run " + last.RunId + " (by the user or another tool), so its commit is "
                    + "no longer the last operation. Undo it in Revit's Undo list if that is intended.", last.RunId);
            }

            return Refuse("No commit by Script Runner is recorded in this Revit session (or it was already undone).", null);
        }

        Commit top = Stack(activeKey)[^1];
        var completion = new TaskCompletionSource<UndoOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending = new PendingUndo(activeKey, top.GroupName, top.RunId, completion);
        uiApplication.PostCommand(RevitCommandId.LookupPostableCommandId(PostableCommand.Undo));
        return new UndoTicket(null, completion.Task);
    }

    private static UndoTicket Refuse(string message, string? runId) => new(new UndoOutcome(false, message, runId), null);

    private void MarkSaved(Document document)
    {
        _unsaved[DocumentKey(document)] = 0;
        PublishUnsaved();
    }

    private void PublishUnsaved()
    {
        if (state is not null)
        {
            state.UnsavedRunnerCommits = _unsaved.Values.Sum();
        }
    }

    private List<Commit> Stack(string key)
    {
        if (!_commits.TryGetValue(key, out List<Commit>? stack))
        {
            stack = [];
            _commits[key] = stack;
        }

        return stack;
    }

    /// <summary>Counts commits from the top of the stack that no other change came after.</summary>
    private int Undoable(string key)
    {
        long current = _changes.GetValueOrDefault(key);
        List<Commit> stack = Stack(key);
        int count = 0;
        for (int i = stack.Count - 1; i >= 0 && stack[i].ChangesAfterCommit == current; i--)
        {
            count++;
        }

        return count;
    }

    private sealed record Commit(string Title, string RunId, string GroupName, long ChangesAfterCommit);

    private sealed record PendingUndo(string DocumentKey, string GroupName, string RunId, TaskCompletionSource<UndoOutcome> Completion);
}
