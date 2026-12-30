using System.Text;

namespace ScriptRunner.Python;

/// <summary>
/// Replaces <c>sys.stdout</c>/<c>sys.stderr</c> during a run. Python hands it text directly, so no
/// byte encoding is involved (inside Revit, IronPython's own stream encoding produced UTF-16).
/// Member names are lowercase because Python calls them as <c>write</c>, <c>flush</c>, ...
/// </summary>
#pragma warning disable IDE1006 // Naming: these names are dictated by Python's file protocol.
#pragma warning disable CA1822 // Members are called by Python on an instance.
public sealed class PythonOutputWriter
{
    private readonly StringBuilder _text = new();
    private readonly int _limit;

    /// <summary>Initializes a new instance of the <see cref="PythonOutputWriter"/> class.</summary>
    /// <param name="limit">Most characters kept.</param>
    public PythonOutputWriter(int limit)
    {
        _limit = limit;
    }

    /// <summary>Gets the encoding name Python code may query.</summary>
    public string encoding => "utf-8";

    /// <summary>Gets a value indicating whether text was dropped because of the limit.</summary>
    public bool Truncated { get; private set; }

    /// <summary>Gets the captured text.</summary>
    public string Text => _text.ToString();

    /// <summary>Writes text (Python <c>file.write</c>).</summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of characters accepted, as Python expects.</returns>
    public int write(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        int room = _limit - _text.Length;
        if (text.Length > room)
        {
            Truncated = true;
            _text.Append(text.AsSpan(0, Math.Max(room, 0)));
        }
        else
        {
            _text.Append(text);
        }

        return text.Length;
    }

    /// <summary>Does nothing; output is kept in memory.</summary>
    public void flush()
    {
    }

    /// <summary>Reports that this is not a terminal.</summary>
    /// <returns>Always <see langword="false"/>.</returns>
    public bool isatty() => false;

    /// <summary>Reports that the stream is writable.</summary>
    /// <returns>Always <see langword="true"/>.</returns>
    public bool writable() => true;
}
#pragma warning restore CA1822
#pragma warning restore IDE1006
