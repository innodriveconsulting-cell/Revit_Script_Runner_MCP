using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Addin.Runs;

/// <summary>
/// Records every Revit failure raised during a run, deletes warnings so no dialog blocks the run,
/// and rolls back the transaction on errors (docs/ARCHITECTURE.md). Used both as the
/// preprocessor of transactions the runner opens and as the <c>FailuresProcessing</c> handler that
/// catches failures from transactions the script opens itself.
/// THREADING RULE: Revit calls it on the main thread.
/// </summary>
internal sealed class FailureCollector : IFailuresPreprocessor
{
    private const int MaxPassesPerTransaction = 5;
    private readonly Dictionary<string, int> _passes = new(StringComparer.Ordinal);

    public List<RunWarning> Failures { get; } = [];

    public List<string> Notes { get; } = [];

    /// <summary>Gets the transactions rolled back because of errors, with their messages, in order.</summary>
    public List<FailedTransaction> FailedTransactions { get; } = [];

    public bool HasErrors { get; private set; }

    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor) => Process(failuresAccessor);

    public void OnFailuresProcessing(object? sender, FailuresProcessingEventArgs e)
    {
        FailureProcessingResult result = Process(e.GetFailuresAccessor());
        e.SetProcessingResult(result);
    }

    private FailureProcessingResult Process(FailuresAccessor accessor)
    {
        IList<FailureMessageAccessor> messages = accessor.GetFailureMessages();
        if (messages.Count == 0)
        {
            return FailureProcessingResult.Continue;
        }

        string transaction = accessor.GetTransactionName();
        string? documentTitle = DocumentTitle(accessor);
        int passes = _passes.TryGetValue(transaction, out int seen) ? seen + 1 : 1;
        _passes[transaction] = passes;
        if (passes > MaxPassesPerTransaction)
        {
            HasErrors = true;
            Notes.Add("Revit kept re-processing failures in transaction '" + transaction + "'; it was rolled back.");
            AddFailed(transaction, ["Revit kept re-processing failures; rolled back."]);
            return FailureProcessingResult.ProceedWithRollBack;
        }

        bool error = false;
        var errorTexts = new List<string>();
        foreach (FailureMessageAccessor message in messages)
        {
            FailureSeverity severity = message.GetSeverity();
            var ids = message.GetFailingElementIds().Concat(message.GetAdditionalElementIds()).Select(id => id.Value).Distinct().ToList();
            bool isWarning = severity == FailureSeverity.Warning;
            Failures.Add(new RunWarning(isWarning ? "Warning" : "Error", message.GetDescriptionText(), ids, documentTitle, transaction));
            if (isWarning)
            {
                accessor.DeleteWarning(message);
            }
            else if (severity != FailureSeverity.None)
            {
                error = true;
                errorTexts.Add(message.GetDescriptionText());
            }
        }

        if (error)
        {
            HasErrors = true;
            AddFailed(transaction, errorTexts);
            return FailureProcessingResult.ProceedWithRollBack;
        }

        return FailureProcessingResult.Continue;
    }

    private static string? DocumentTitle(FailuresAccessor accessor)
    {
        try
        {
            return accessor.GetDocument()?.Title;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            return null;
        }
    }

    private void AddFailed(string transaction, List<string> messages)
    {
        string name = string.IsNullOrEmpty(transaction) ? "(unnamed transaction)" : transaction;
        int existing = FailedTransactions.FindIndex(f => string.Equals(f.Name, name, StringComparison.Ordinal));
        if (existing >= 0)
        {
            FailedTransactions[existing] = FailedTransactions[existing] with
            {
                Messages = FailedTransactions[existing].Messages.Concat(messages).Distinct(StringComparer.Ordinal).ToList(),
            };
        }
        else
        {
            FailedTransactions.Add(new FailedTransaction(name, messages.Distinct(StringComparer.Ordinal).ToList()));
        }
    }
}
