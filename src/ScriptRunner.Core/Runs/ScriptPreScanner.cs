using System.Globalization;
using System.Text.RegularExpressions;

namespace ScriptRunner.Core.Runs;

/// <summary>
/// Text scan run before a script, for patterns that are almost always wrong in an unattended run
/// (docs/ARCHITECTURE.md). A safety net, not a security boundary: comments are
/// ignored, but text inside strings can still match.
/// </summary>
public static partial class ScriptPreScanner
{
    /// <summary>Scans a script.</summary>
    /// <param name="code">The script text.</param>
    /// <returns>The findings, in line order.</returns>
    public static IReadOnlyList<ScanFinding> Scan(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var findings = new List<ScanFinding>();
        string[] lines = code.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var liveCollectors = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < lines.Length; index++)
        {
            string line = StripComment(lines[index]);
            int number = index + 1;
            if (line.Trim().Length == 0)
            {
                continue;
            }

            TrackCollectorVariable(line, liveCollectors);
            if (DeleteInLiveCollectorLoop(lines, index, liveCollectors) is int deleteLine)
            {
                findings.Add(new ScanFinding(deleteLine + 1, false, "Deletes elements inside a loop over a live FilteredElementCollector (loop on line "
                    + number.ToString(CultureInfo.InvariantCulture) + ": '" + Quote(lines[index]) + "'). Under IronPython the next step of "
                    + "the loop then fails with 'The iterator cannot proceed due to changes made to the Element table'. Loop over a copy "
                    + "instead: for x in list(FilteredElementCollector(...)...): or collect ids first with .ToElementIds().", Quote(lines[deleteLine])));
            }

            if (UserInterface().IsMatch(line))
            {
                findings.Add(new ScanFinding(number, true, "Shows a dialog or window, which would wait forever for a click: nobody is at the screen. "
                    + "Return information in OUT or print() instead."));
            }

            if (InputCall().IsMatch(line))
            {
                findings.Add(new ScanFinding(number, true, "Calls input(), which cannot be answered in an unattended run. Pass values in 'inputs' (IN) instead."));
            }

            Match save = SaveOrSync().Match(line);
            if (save.Success)
            {
                string receiver = save.Groups["receiver"].Value;
                string call = save.Groups["call"].Value;
                findings.Add(TargetDocument().IsMatch(receiver)
                    ? new ScanFinding(number, false, call + " on the target document: Revit refuses most of these during a run, and anything "
                        + "written to disk cannot be rolled back. Saving stays with the user.")
                    : new ScanFinding(number, false, call + " on '" + receiver + "', not the target document (for example a family opened "
                        + "with EditFamily and saved to a temporary folder, which is normal). Files written are not rolled back.", Informational: true));
            }

            if (EventSubscription().IsMatch(line))
            {
                findings.Add(new ScanFinding(number, false, "Subscribes to a Revit event or registers an updater; that code keeps running after the "
                    + "script ends and is not undone."));
            }

            if (CatchAll().IsMatch(line))
            {
                findings.Add(new ScanFinding(number, false, "Bare 'except:' (or except BaseException/SystemExit) also catches Script Runner's "
                    + "time and memory stop; inside an endless loop the run could then not be stopped. Catch Exception instead."));
            }

            if (EndlessLoopHeader().IsMatch(line) && !BlockContainsBreak(lines, index))
            {
                findings.Add(new ScanFinding(number, false, "'while True' without 'break' in its block: the loop can only end by an exception or "
                    + "the time limit."));
            }
        }

        return findings
            .Select(f => f.Source is null ? f with { Source = Quote(lines[f.Line - 1]) } : f)
            .OrderBy(f => f.Line)
            .ToList();
    }

    /// <summary>Formats a finding for the result notes.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>The note text.</returns>
    public static string Describe(ScanFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        string kind = finding.Blocking ? "Refused" : finding.Informational ? "Note" : "Warning";
        string quoted = string.IsNullOrEmpty(finding.Source) ? string.Empty : " ('" + finding.Source + "')";
        return kind + ": line " + finding.Line.ToString(CultureInfo.InvariantCulture) + quoted + ": " + finding.Message;
    }

    /// <summary>Returns the trimmed source line, shortened to 120 characters, for quoting in a note.</summary>
    private static string Quote(string line)
    {
        string text = line.Trim();
        return text.Length <= 120 ? text : text[..117] + "...";
    }

    private static void TrackCollectorVariable(string line, HashSet<string> liveCollectors)
    {
        Match assignment = Assignment().Match(line);
        if (!assignment.Success)
        {
            return;
        }

        string name = assignment.Groups["name"].Value;
        string value = assignment.Groups["value"].Value;
        if (IsLiveCollector(value, liveCollectors))
        {
            liveCollectors.Add(name);
        }
        else
        {
            liveCollectors.Remove(name);
        }
    }

    private static bool IsLiveCollector(string expression, HashSet<string> liveCollectors)
    {
        string text = expression.Trim();
        if (Materialized().IsMatch(text))
        {
            return false;
        }

        if (text.StartsWith("FilteredElementCollector(", StringComparison.Ordinal) || text.StartsWith("FilteredElementCollector (", StringComparison.Ordinal))
        {
            return true;
        }

        Match head = LeadingName().Match(text);
        return head.Success && liveCollectors.Contains(head.Value);
    }

    /// <summary>Returns the 0-based line of the first <c>.Delete(</c> inside a for-loop over a live collector, if any.</summary>
    private static int? DeleteInLiveCollectorLoop(string[] lines, int header, HashSet<string> liveCollectors)
    {
        Match loop = ForLoopHeader().Match(StripComment(lines[header]));
        if (!loop.Success || !IsLiveCollector(loop.Groups["iterable"].Value, liveCollectors))
        {
            return null;
        }

        int headerIndent = Indent(lines[header]);
        for (int i = header + 1; i < lines.Length; i++)
        {
            string body = StripComment(lines[i]);
            if (body.Trim().Length == 0)
            {
                continue;
            }

            if (Indent(body) <= headerIndent)
            {
                return null;
            }

            if (DeleteCall().IsMatch(body))
            {
                return i;
            }
        }

        return null;
    }

    private static string StripComment(string line)
    {
        int hash = line.IndexOf('#', StringComparison.Ordinal);
        return hash >= 0 ? line[..hash] : line;
    }

    private static int Indent(string line) => line.Length - line.TrimStart(' ', '\t').Length;

    private static bool BlockContainsBreak(string[] lines, int header)
    {
        int headerIndent = Indent(lines[header]);
        for (int i = header + 1; i < lines.Length; i++)
        {
            string body = StripComment(lines[i]);
            if (body.Trim().Length == 0)
            {
                continue;
            }

            if (Indent(body) <= headerIndent)
            {
                return false;
            }

            if (BreakOrReturn().IsMatch(body))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"\bTaskDialog\s*\.\s*Show\s*\(|\bMessageBox\b|System\.Windows\.Forms|\bShowDialog\s*\(|\bPickObjects?\s*\(|\bPickPoint\s*\(|\bPickElementsByRectangle\s*\(")]
    private static partial Regex UserInterface();

    [GeneratedRegex(@"(?<![\w.])input\s*\(")]
    private static partial Regex InputCall();

    [GeneratedRegex(@"(?<receiver>[\w.\]\[()]*?)\s*\.\s*(?<call>Save|SaveAs|SynchronizeWithCentral|Close)\s*\(")]
    private static partial Regex SaveOrSync();

    [GeneratedRegex(@"^(doc|uidoc\.Document|__revit__\.ActiveUIDocument\.Document|DocumentManager\.Instance\.CurrentDBDocument|\w+\.ActiveUIDocument\.Document)$")]
    private static partial Regex TargetDocument();

    [GeneratedRegex(@"\.\s*\w+\s*\+=\s*[A-Za-z_]|\bUpdaterRegistry\b")]
    private static partial Regex EventSubscription();

    [GeneratedRegex(@"^\s*except\s*(:|\(?\s*(BaseException|SystemExit)\b)")]
    private static partial Regex CatchAll();

    [GeneratedRegex(@"^\s*while\s+(True|1)\s*:")]
    private static partial Regex EndlessLoopHeader();

    [GeneratedRegex(@"^\s*(?<name>[A-Za-z_]\w*)\s*=(?!=)\s*(?<value>.+)$")]
    private static partial Regex Assignment();

    [GeneratedRegex(@"^\s*for\s+.+?\s+in\s+(?<iterable>.+?)\s*:\s*$")]
    private static partial Regex ForLoopHeader();

    [GeneratedRegex(@"^(list|tuple|sorted|set)\s*\(|\.(ToElements|ToElementIds|ToList|FirstElement|FirstElementId|GetElementCount)\s*\(")]
    private static partial Regex Materialized();

    [GeneratedRegex(@"^[A-Za-z_]\w*")]
    private static partial Regex LeadingName();

    [GeneratedRegex(@"\.\s*Delete\s*\(")]
    private static partial Regex DeleteCall();

    [GeneratedRegex(@"^\s*(break|return)\b")]
    private static partial Regex BreakOrReturn();
}
