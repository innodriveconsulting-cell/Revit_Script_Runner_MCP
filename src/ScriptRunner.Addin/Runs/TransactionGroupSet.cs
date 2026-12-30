using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace ScriptRunner.Addin.Runs;

/// <summary>
/// One Revit transaction group per open, editable, non-linked document, so everything a
/// script changes can be rolled back or kept together. Main thread only.
/// </summary>
internal sealed class TransactionGroupSet : IDisposable
{
    private readonly List<(Document Document, TransactionGroup Group)> _groups = [];

    private TransactionGroupSet()
    {
    }

    /// <summary>Starts the groups. Returns <see langword="null"/> when the target document's group cannot start.</summary>
    public static TransactionGroupSet? Start(Application application, Document target, string name, List<string> notes, out string? failure)
    {
        failure = null;
        var set = new TransactionGroupSet();
        if (!set.TryStart(target, name))
        {
            set.Dispose();
            failure = "Could not start a transaction group on '" + target.Title + "'. Another transaction may be open "
                + "(a command or edit mode in Revit). Finish it and try again.";
            return null;
        }

        foreach (Document document in application.Documents)
        {
            if (document.Equals(target) || document.IsLinked || document.IsReadOnly)
            {
                continue;
            }

            if (!set.TryStart(document, name))
            {
                notes.Add("Could not start a transaction group on the other open document '" + document.Title
                    + "'; changes the script makes there cannot be rolled back.");
            }
        }

        return set;
    }

    /// <summary>Merges every group into one undo entry per document.</summary>
    public List<string> Assimilate() => ForEachStarted(group => group.Assimilate(), "keep");

    /// <summary>Rolls back every group.</summary>
    public List<string> RollBack() => ForEachStarted(group => group.RollBack(), "roll back");

    public void Dispose()
    {
        foreach ((Document _, TransactionGroup group) in _groups)
        {
            group.Dispose();
        }

        _groups.Clear();
    }

    private bool TryStart(Document document, string name)
    {
        if (document.IsModifiable)
        {
            return false;
        }

        var group = new TransactionGroup(document, name);
        if (group.Start() != TransactionStatus.Started)
        {
            group.Dispose();
            return false;
        }

        _groups.Add((document, group));
        return true;
    }

    private List<string> ForEachStarted(Func<TransactionGroup, TransactionStatus> action, string verb)
    {
        var problems = new List<string>();
        foreach ((Document document, TransactionGroup group) in _groups)
        {
            try
            {
                if (group.IsValidObject && group.HasStarted() && !group.HasEnded())
                {
                    action(group);
                }
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                problems.Add("Could not " + verb + " the changes in '" + SafeTitle(document) + "': " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                problems.Add("Could not " + verb + " the changes in '" + SafeTitle(document) + "': " + ex.Message);
            }
        }

        return problems;
    }

    private static string SafeTitle(Document document) => document.IsValidObject ? document.Title : "(closed document)";
}
