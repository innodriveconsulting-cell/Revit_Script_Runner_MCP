using Autodesk.Revit.UI.Events;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Addin.Runs;

/// <summary>
/// Answers dialogs Revit tries to show during a run with Cancel (or Close) and records them
/// (docs/ARCHITECTURE.md). In commit mode any such dialog makes the run fail and roll back.
/// THREADING RULE: Revit calls it on the main thread.
/// </summary>
internal sealed class DialogInterceptor(IReadOnlyDictionary<string, int> configuredAnswers, IReadOnlyList<RunWarning>? failures = null)
{
    private const int CancelResult = 2;
    private const int CloseResult = 8;

    public List<RunDialog> Dialogs { get; } = [];

    /// <summary>Gets the number of dialogs answered without a configured answer.</summary>
    public int UnknownCount { get; private set; }

    public void OnDialogBoxShowing(object? sender, DialogBoxShowingEventArgs e)
    {
        string message = e switch
        {
            TaskDialogShowingEventArgs task => task.Message,
            MessageBoxShowingEventArgs box => box.Message,
            _ => string.Empty,
        };

        // Revit's own warning dialog carries no text; name the failure recorded just before it.
        string? related = string.IsNullOrEmpty(message) && failures is { Count: > 0 }
            ? failures[^1].Message + (failures[^1].DocumentTitle is { } title ? " (in '" + title + "')" : string.Empty)
            : null;

        string answer;
        string id = e.DialogId ?? string.Empty;
        if (id.Length > 0 && configuredAnswers.TryGetValue(id, out int configured) && e.OverrideResult(configured))
        {
            Dialogs.Add(new RunDialog(id, message ?? string.Empty, "configured answer " + configured.ToString(System.Globalization.CultureInfo.InvariantCulture), related));
            return;
        }

        UnknownCount++;
        if (e.OverrideResult(CancelResult))
        {
            answer = "Cancel";
        }
        else if (e.OverrideResult(CloseResult))
        {
            answer = "Close";
        }
        else
        {
            answer = "not overridable: Revit showed the dialog";
        }

        Dialogs.Add(new RunDialog(id, message ?? string.Empty, answer, related));
    }
}
