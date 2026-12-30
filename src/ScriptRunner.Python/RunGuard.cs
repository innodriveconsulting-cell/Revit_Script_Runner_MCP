using System.Diagnostics;
using System.Globalization;
using IronPython.Runtime.Exceptions;
using Microsoft.Scripting.Hosting;
using ScriptRunner.Core.Scripting;

namespace ScriptRunner.Python;

/// <summary>
/// Python trace hook that stops a script at its time or memory limit (docs/ARCHITECTURE.md).
/// It raises SystemExit, which ordinary <c>except Exception</c> clauses do not catch, and re-arms
/// tracing before raising because IronPython switches tracing off when a trace function raises.
/// </summary>
internal sealed class RunGuard
{
    private const int MemoryCheckInterval = 4096;
    private readonly ScriptEngine _engine;
    private readonly long _deadline;
    private readonly long _memoryCeiling;
    private readonly TracebackDelegate _trace;
    private int _events;

    public RunGuard(ScriptEngine engine, ScriptLimits limits)
    {
        _engine = engine;
        _deadline = Stopwatch.GetTimestamp() + (long)(limits.Timeout.TotalSeconds * Stopwatch.Frequency);
        _memoryCeiling = GC.GetTotalMemory(forceFullCollection: false) + limits.MaxManagedMemoryGrowthBytes;
        Limits = limits;
        _trace = OnTrace;
    }

    public ScriptLimits Limits { get; }

    public ScriptStop Stop { get; private set; }

    public void Arm() => IronPython.Hosting.Python.SetTrace(_engine, _trace);

    public void Disarm() => IronPython.Hosting.Python.SetTrace(_engine, null);

    public string Describe() => Stop switch
    {
        ScriptStop.Timeout => "Stopped by Script Runner: the time limit of "
            + Limits.Timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)
            + " s was reached. Split the work into smaller runs or raise timeout_s.",
        ScriptStop.MemoryLimit => "Stopped by Script Runner: managed memory grew by more than "
            + (Limits.MaxManagedMemoryGrowthBytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture)
            + " MB. Process elements in batches and avoid keeping large lists.",
        _ => string.Empty,
    };

    private TracebackDelegate OnTrace(TraceBackFrame frame, string result, object payload)
    {
        if (Stop == ScriptStop.None)
        {
            if (Stopwatch.GetTimestamp() > _deadline)
            {
                Stop = ScriptStop.Timeout;
            }
            else if (++_events % MemoryCheckInterval == 0 && GC.GetTotalMemory(forceFullCollection: false) > _memoryCeiling)
            {
                Stop = ScriptStop.MemoryLimit;
            }
        }

        if (Stop != ScriptStop.None)
        {
            Arm();
            throw new SystemExitException(Describe());
        }

        return _trace;
    }
}
