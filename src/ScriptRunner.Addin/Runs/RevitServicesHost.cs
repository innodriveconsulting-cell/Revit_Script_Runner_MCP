using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ScriptRunner.Addin.Runs;

/// <summary>
/// The object behind the Python RevitServices stand-in (docs/ARCHITECTURE.md).
/// Mirrors Dynamo's automatic transaction: EnsureInTransaction opens one transaction (inside the
/// run's transaction group, with the run's failure collector), TransactionTaskDone keeps it open,
/// ForceCloseTransaction commits it. Anything still open at the end of the script is committed
/// if the script succeeded, as Dynamo does, and rolled back otherwise.
/// Public because IronPython calls it. THREADING RULE: main thread only (called from the script).
/// </summary>
public sealed class RevitServicesHost
{
    private readonly UIApplication _uiApplication;
    private readonly Document _document;
    private readonly IFailuresPreprocessor _failures;
    private readonly string _transactionName;
    private Transaction? _open;
    private Document? _openDocument;

    internal RevitServicesHost(UIApplication uiApplication, Document document, IFailuresPreprocessor failures, string runId)
    {
        _uiApplication = uiApplication;
        _document = document;
        _failures = failures;
        _transactionName = "AI Script " + runId + " (TransactionManager)";
    }

    /// <summary>Gets the run's target document (Dynamo: DocumentManager.Instance.CurrentDBDocument).</summary>
    public Document CurrentDBDocument => _document;

    /// <summary>Gets the UI document of the target document.</summary>
    public UIDocument CurrentUIDocument
    {
        get
        {
            UIDocument? active = _uiApplication.ActiveUIDocument;
            return active is not null && active.Document.Equals(_document) ? active : new UIDocument(_document);
        }
    }

    /// <summary>Gets the Revit UI application.</summary>
    public UIApplication CurrentUIApplication => _uiApplication;

    /// <summary>Gets a value indicating whether a TransactionManager transaction is open.</summary>
    public bool HasOpenTransaction => _open is { IsValidObject: true } && _open.GetStatus() == TransactionStatus.Started;

    /// <summary>Opens a transaction on the document unless one is already open on it.</summary>
    /// <param name="document">The document to modify.</param>
    public void EnsureInTransaction(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (HasOpenTransaction)
        {
            if (_openDocument is not null && _openDocument.Equals(document))
            {
                return;
            }

            ForceCloseTransaction();
        }

        var transaction = new Transaction(document, _transactionName);
        FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(_failures);
        transaction.SetFailureHandlingOptions(options);
        if (transaction.Start() != TransactionStatus.Started)
        {
            transaction.Dispose();
            throw new InvalidOperationException("TransactionManager could not start a transaction on '" + document.Title
                + "'. Another transaction may already be open: commit or roll back your own Transaction first.");
        }

        _open = transaction;
        _openDocument = document;
    }

    /// <summary>Marks a step done. As in Dynamo, the transaction stays open until closed.</summary>
#pragma warning disable CA1822 // Instance member: Python calls it through TransactionManager.Instance.
    public void TransactionTaskDone()
#pragma warning restore CA1822
    {
    }

    /// <summary>Commits and closes the open transaction, if any.</summary>
    public void ForceCloseTransaction()
    {
        if (_open is null)
        {
            return;
        }

        Transaction transaction = _open;
        _open = null;
        _openDocument = null;
        try
        {
            if (transaction.IsValidObject && transaction.GetStatus() == TransactionStatus.Started)
            {
                transaction.Commit();
            }
        }
        finally
        {
            transaction.Dispose();
        }
    }

    /// <summary>Closes a transaction left open by the script: commit if it succeeded, roll back otherwise.</summary>
    internal void CloseAtEnd(bool scriptSucceeded, List<string> notes)
    {
        if (!HasOpenTransaction)
        {
            _open?.Dispose();
            _open = null;
            _openDocument = null;
            return;
        }

        if (scriptSucceeded)
        {
            ForceCloseTransaction();
            notes.Add("The TransactionManager transaction was still open at the end of the script; it was committed inside "
                + "the run's transaction group (Dynamo behaviour).");
            return;
        }

        Transaction transaction = _open!;
        _open = null;
        _openDocument = null;
        transaction.RollBack();
        transaction.Dispose();
        notes.Add("The TransactionManager transaction was still open when the script failed; it was rolled back.");
    }
}
