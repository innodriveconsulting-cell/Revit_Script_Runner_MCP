using System.Diagnostics;
using System.Globalization;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using ScriptRunner.Core.Logging;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Runs;
using ScriptRunner.Core.Scripting;

namespace ScriptRunner.Addin.Runs;

/// <summary>
/// Runs one script inside transaction groups and builds the result (docs/ARCHITECTURE.md).
/// THREADING RULE: called only from the ExternalEvent handler, on Revit's main thread.
/// </summary>
internal sealed class RevitRunHandler(IScriptEngine engine, IRunnerLogger logger, UndoService undo, DryRunRegistry dryRuns)
{
    public string EngineName => engine.Name;

    public RunResult Run(UIApplication uiApplication, RunRequest request)
    {
        var clock = Stopwatch.StartNew();
        var result = new RunResult { RunId = request.RunId, Engine = engine.Name, Mode = request.ModeName };
        Application application = uiApplication.Application;
        RunPolicy policy = request.Policy;

        Document? target = ResolveDocument(uiApplication, request.DocumentTitle, out string? problem);
        if (target is null)
        {
            return Reject(result, problem!, clock);
        }

        result.Document = new RunDocument(target.Title, target.PathName ?? string.Empty);
        Document? activeDocument = uiApplication.ActiveUIDocument?.Document;
        result.ActiveDocument = activeDocument?.Title;
        if (activeDocument is not null && !activeDocument.Equals(target))
        {
            result.Notes.Add("The target '" + target.Title + "' is not the active document ('" + activeDocument.Title + "'): uidoc is a "
                + "UIDocument of the target, but the visible view and the user's selection belong to '" + activeDocument.Title + "'.");
        }
        if (target.IsReadOnly)
        {
            return Reject(result, "Document '" + target.Title + "' is read-only; scripts cannot change it.", clock);
        }

        string targetKey = DocumentKey(target);
        string dryRunKey = DryRunRegistry.Key(request.ScriptSha256, request.Inputs, targetKey);
        if (request.Mode == RunMode.Commit)
        {
            string? blockedBy = TitlePattern.FirstMatch(policy.BlockedDocumentTitlePatterns, target.Title);
            if (blockedBy is not null)
            {
                return Reject(result, "Document '" + target.Title + "' is blocked for commit by config: blockedDocumentTitlePatterns ('"
                    + blockedBy + "'). A dry_run is still allowed.", clock);
            }

            if (policy.RequireDryRunBeforeCommit && !dryRuns.HasRecent(dryRunKey))
            {
                return Reject(result, "Commit refused: config requireDryRunBeforeCommit is on and no successful dry_run of this exact "
                    + "script and inputs on '" + target.Title + "' ran in the last 30 minutes. Run it as dry_run first, check the result, "
                    + "then commit the same script with the same inputs.", clock);
            }
        }

        var documentsBefore = new HashSet<string>(OpenDocumentKeys(application), StringComparer.Ordinal);
        using TransactionGroupSet? groups = TransactionGroupSet.Start(application, target, GroupName(request.RunId), result.Notes, out string? groupFailure);
        if (groups is null)
        {
            return Reject(result, groupFailure!, clock);
        }

        result.Notes.AddRange(request.ScanWarnings);
        var changes = new ChangeCollector();
        var failures = new FailureCollector();
        var dialogs = new DialogInterceptor(policy.DialogAutoAnswers, failures.Failures);
        void OnDocumentChanged(object? sender, DocumentChangedEventArgs e) => Record(e, changes);

        var services = new RevitServicesHost(uiApplication, target, failures, request.RunId);
        ScriptOutcome outcome;
        Document? kept = null;
        undo.BeginRun();
        try
        {
            application.DocumentChanged += OnDocumentChanged;
            application.FailuresProcessing += failures.OnFailuresProcessing;
            uiApplication.DialogBoxShowing += dialogs.OnDialogBoxShowing;
            try
            {
                outcome = engine.Execute(new ScriptRequest(request.Code, request.ScriptName, Globals(uiApplication, target), request.Inputs, request.Limits, services));

                // Still inside the event subscriptions: committing may raise failures or dialogs.
                services.CloseAtEnd(outcome.Succeeded, result.Notes);
            }
            finally
            {
                uiApplication.DialogBoxShowing -= dialogs.OnDialogBoxShowing;
                application.FailuresProcessing -= failures.OnFailuresProcessing;
                application.DocumentChanged -= OnDocumentChanged;
            }

            result.Stdout = outcome.Stdout;
            result.Stderr = outcome.Stderr;
            result.Traceback = outcome.Traceback;
            result.Notes.AddRange(outcome.Notes);
            result.Warnings.AddRange(failures.Failures);
            result.Notes.AddRange(failures.Notes);
            result.Dialogs.AddRange(dialogs.Dialogs);
            result.FailedTransactions.AddRange(failures.FailedTransactions);
            result.Status = Classify(outcome, failures, dialogs, request.Mode, result);

            // Serialise OUT before any rollback, while new elements still exist.
            result.Out = new OutSerializer(RevitValueConverter.Convert).Serialize(outcome.Out, result.Notes);

            bool leftOpen = CloseLeftoverTransactions(outcome.GlobalValues, application, result.Notes);
            if (leftOpen && result.Status == RunStatus.Success)
            {
                result.Status = RunStatus.ScriptError;
            }

            bool keep = request.Mode == RunMode.Commit && result.Status == RunStatus.Success;
            (int added, int modified, int deleted) = changes.Counts(targetKey);
            int changed = added + modified + deleted;
            if (keep && changed > policy.MaxChangedElements)
            {
                keep = false;
                result.Status = RunStatus.Rejected;
                result.Notes.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Commit refused: the run changed {0} elements, above the limit set in config (maxChangedElements: {1}). Everything "
                        + "was rolled back. Check changeSummaryByCategory; split the work or ask the user to raise the limit.",
                    changed,
                    policy.MaxChangedElements));
            }

            // Describe listed elements now, while added elements still exist (a rollback removes them).
            DescribeListed(target, targetKey, changes, policy.MaxListedChanges, ChangeKind.Added);
            DescribeListed(target, targetKey, changes, policy.MaxListedChanges, ChangeKind.Modified);

            List<string> endProblems = keep ? groups.Assimilate() : groups.RollBack();
            result.Notes.AddRange(endProblems);
            result.Committed = keep && endProblems.Count == 0;
            if (keep && endProblems.Count > 0)
            {
                result.Status = RunStatus.RevitError;
            }

            if (!keep && request.Mode == RunMode.Commit && result.Status != RunStatus.Rejected)
            {
                result.Notes.Add("Nothing was kept: the run did not succeed, so all changes were rolled back.");
            }

            if (request.Mode == RunMode.DryRun && result.Status == RunStatus.Success && !result.Partial)
            {
                dryRuns.Record(dryRunKey);
            }

            kept = result.Committed ? target : null;
        }
        finally
        {
            undo.EndRun(kept, request.RunId, GroupName(request.RunId));
        }

        CloseDocumentsOpenedByScript(application, documentsBefore, result.Notes);
        if (!result.Committed)
        {
            ResolveDeletedCategories(target, targetKey, changes);
            DescribeListed(target, targetKey, changes, policy.MaxListedChanges, ChangeKind.Deleted);
        }
        else if (request.KnownDeleted is not null)
        {
            // Deleted elements are gone after a commit; take what the matching dry run learnt.
            changes.ApplyKnown(targetKey, request.KnownDeleted);
        }

        changes.WriteTo(targetKey, result, policy.MaxListedChanges);
        ReportOtherDocuments(changes, targetKey, result);

        result.DurationMs = clock.ElapsedMilliseconds;
        logger.Log(RunnerLogLevel.Info, "Run on '" + target.Title + "' ended: " + result.Status + ".", request.RunId);
        return result;
    }

    private static string GroupName(string runId) => "AI Script Run " + runId;

    private static IEnumerable<string> OpenDocumentKeys(Application application)
    {
        foreach (Document document in application.Documents)
        {
            yield return DocumentKey(document);
        }
    }

    /// <summary>
    /// Closes documents the script opened (for example with EditFamily) and left open. A document
    /// that still has an open transaction cannot be closed through the API; it is reported instead.
    /// </summary>
    private static void CloseDocumentsOpenedByScript(Application application, HashSet<string> before, List<string> notes)
    {
        var leftOpen = new List<Document>();
        foreach (Document document in application.Documents)
        {
            if (!document.IsLinked && !before.Contains(DocumentKey(document)))
            {
                leftOpen.Add(document);
            }
        }

        foreach (Document document in leftOpen)
        {
            string title = document.Title;
            if (document.IsModifiable)
            {
                notes.Add("The script left '" + title + "' open with an unfinished transaction; it cannot be closed from here. "
                    + "Close Revit without saving that document before relying on it.");
                continue;
            }

            try
            {
                document.Close(false);
                notes.Add("Closed '" + title + "', which the script opened and did not close (not saved).");
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                notes.Add("The script left '" + title + "' open and it could not be closed: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                notes.Add("The script left '" + title + "' open and it could not be closed: " + ex.Message);
            }
        }
    }

    /// <summary>
    /// Status precedence: timeout, then the script's own error, then Revit errors and (in commit
    /// mode) dialogs answered automatically, which must not be kept. A dry run that finished
    /// although Revit rolled back some of its transactions stays success, marked partial.
    /// </summary>
    private static string Classify(ScriptOutcome outcome, FailureCollector failures, DialogInterceptor dialogs, RunMode mode, RunResult result)
    {
        List<string> notes = result.Notes;
        if (outcome.Stop == ScriptStop.Timeout)
        {
            return RunStatus.Timeout;
        }

        if (!outcome.Succeeded)
        {
            return RunStatus.ScriptError;
        }

        if (failures.HasErrors && mode == RunMode.DryRun)
        {
            result.Partial = true;
            notes.Add("Partial: Revit rolled back " + failures.FailedTransactions.Count + " of the script's transactions because of "
                + "errors (see failedTransactions); the rest of the script ran. Fix those before committing: a commit with the same "
                + "errors is rolled back completely, and commit_dry_run does not accept a partial dry run.");
        }
        else if (failures.HasErrors)
        {
            notes.Add("Revit reported an error (see warnings with severity Error); the affected transaction was rolled back "
                + "and the run is not kept.");
            return RunStatus.RevitError;
        }

        if (mode == RunMode.Commit && dialogs.UnknownCount > 0)
        {
            notes.Add("Revit showed a dialog during a commit and it was answered automatically; a result that depended on an "
                + "unreviewed answer is not kept. Read 'dialogs', then rerun as dry_run to inspect.");
            return RunStatus.RevitError;
        }

        if (dialogs.Dialogs.Count > 0)
        {
            notes.Add("Revit showed a dialog and it was answered automatically (see 'dialogs').");
        }

        return RunStatus.Success;
    }

    private static RunResult Reject(RunResult result, string reason, Stopwatch clock)
    {
        result.Status = RunStatus.Rejected;
        result.Notes.Add(reason);
        result.DurationMs = clock.ElapsedMilliseconds;
        return result;
    }

    private static Document? ResolveDocument(UIApplication uiApplication, string? title, out string? problem)
    {
        problem = null;
        if (title is null)
        {
            Document? active = uiApplication.ActiveUIDocument?.Document;
            if (active is null)
            {
                problem = "No document is active in Revit. Open a model, or pass 'document' with the title of an open one.";
            }

            return active;
        }

        var candidates = new List<string>();
        foreach (Document document in uiApplication.Application.Documents)
        {
            if (document.IsLinked)
            {
                continue;
            }

            if (string.Equals(document.Title, title, StringComparison.Ordinal))
            {
                return document;
            }

            candidates.Add(document.Title);
        }

        problem = "No open document is titled '" + title + "'. Open documents: " + string.Join(", ", candidates.Select(t => "'" + t + "'")) + ".";
        return null;
    }

    private static Dictionary<string, object?> Globals(UIApplication uiApplication, Document target)
    {
        UIDocument? active = uiApplication.ActiveUIDocument;
        UIDocument uiDocument = active is not null && active.Document.Equals(target) ? active : new UIDocument(target);
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["doc"] = target,
            ["uidoc"] = uiDocument,
            ["uiapp"] = uiApplication,
            ["app"] = uiApplication.Application,
            ["__revit__"] = uiApplication,
        };
    }

    private static string DocumentKey(Document document) =>
        string.IsNullOrEmpty(document.PathName) ? document.Title : document.PathName;

    private static void Record(DocumentChangedEventArgs e, ChangeCollector changes)
    {
        Document document = e.GetDocument();
        string key = DocumentKey(document);
        foreach (ElementId id in e.GetAddedElementIds())
        {
            Element? element = document.GetElement(id);
            changes.Record(key, ChangeKind.Added, id.Value, ElementDescriber.CategoryName(element), ElementDescriber.Role(element));
        }

        foreach (ElementId id in e.GetModifiedElementIds())
        {
            Element? element = document.GetElement(id);
            changes.Record(key, ChangeKind.Modified, id.Value, ElementDescriber.CategoryName(element), ElementDescriber.Role(element));
        }

        foreach (ElementId id in e.GetDeletedElementIds())
        {
            changes.Record(key, ChangeKind.Deleted, id.Value, category: null);
        }
    }

    private static void DescribeListed(Document target, string targetKey, ChangeCollector changes, int maxListed, ChangeKind kind)
    {
        foreach (long id in changes.ListedIds(targetKey, kind, maxListed))
        {
            if (ElementDescriber.Describe(target, id) is ElementDetail detail)
            {
                changes.SetDetail(targetKey, detail);
            }
        }
    }

    private static void ResolveDeletedCategories(Document target, string targetKey, ChangeCollector changes)
    {
        // After a rollback, deleted elements exist again, so their categories can be read.
        foreach (long id in changes.DeletedWithoutCategory(targetKey))
        {
            Element? element = target.GetElement(new ElementId(id));
            string? category = ElementDescriber.CategoryName(element);
            if (category is not null)
            {
                changes.SetCategory(targetKey, id, category);
            }

            changes.SetRole(targetKey, id, ElementDescriber.Role(element));
        }
    }

    private static void ReportOtherDocuments(ChangeCollector changes, string targetKey, RunResult result)
    {
        foreach (string key in changes.ChangedDocuments.Where(k => !string.Equals(k, targetKey, StringComparison.Ordinal)))
        {
            (int added, int modified, int deleted) = changes.Counts(key);
            result.Notes.Add(string.Format(
                CultureInfo.InvariantCulture,
                "The script also changed '{0}': {1} added, {2} modified, {3} deleted ({4}).",
                Path.GetFileName(key),
                added,
                modified,
                deleted,
                result.Committed ? "kept" : "rolled back"));
        }
    }

    /// <summary>Rolls back transactions the script left open. Returns true if any were open.</summary>
    private static bool CloseLeftoverTransactions(IReadOnlyList<object?> globals, Application application, List<string> notes)
    {
        bool found = false;
        foreach (SubTransaction sub in globals.OfType<SubTransaction>().Where(s => s.IsValidObject && s.GetStatus() == TransactionStatus.Started))
        {
            sub.RollBack();
            found = true;
            notes.Add("The script left a SubTransaction open; it was rolled back.");
        }

        foreach (Transaction transaction in globals.OfType<Transaction>().Where(t => t.IsValidObject && t.GetStatus() == TransactionStatus.Started))
        {
            string name = transaction.GetName();
            transaction.RollBack();
            found = true;
            notes.Add("The script left transaction '" + name + "' open; it was rolled back. Commit or roll back every transaction you start.");
        }

        foreach (Document document in application.Documents)
        {
            if (!document.IsLinked && document.IsModifiable)
            {
                found = true;
                notes.Add("A transaction is still open in '" + document.Title + "' and could not be reached from the script's "
                    + "globals (for example a local variable inside a function). Use try/finally to commit or roll back.");
            }
        }

        return found;
    }
}
