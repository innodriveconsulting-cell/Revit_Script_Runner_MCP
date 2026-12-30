using System.Collections;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Scripting;

namespace ScriptRunner.Python.Tests;

public sealed class IronPythonEngineTests
{
    private static readonly IronPythonEngine Engine = new([typeof(Uri).Assembly]);

    private static ScriptOutcome Run(string code, JsonArray? inputs = null, Dictionary<string, object?>? globals = null) =>
        Engine.Execute(new ScriptRequest(code, "test_script.py", globals ?? [], inputs ?? []));

    [Fact]
    public void ReturnsOutAndStdout()
    {
        ScriptOutcome outcome = Run("print('hello')\nOUT = 'world'\n");
        Assert.True(outcome.Succeeded);
        Assert.Equal("world", outcome.Out);
        Assert.Equal("hello" + Environment.NewLine, outcome.Stdout.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal));
        Assert.Null(outcome.Traceback);
    }

    [Fact]
    public void TracebackNamesTheScriptAndLine()
    {
        ScriptOutcome outcome = Run("a = 1\nb = 2\nraise ValueError('bad value')\n");
        Assert.False(outcome.Succeeded);
        Assert.Equal("ValueError", outcome.ErrorType);
        Assert.Contains("test_script.py", outcome.Traceback, StringComparison.Ordinal);
        Assert.Contains("line 3", outcome.Traceback, StringComparison.Ordinal);
        Assert.Contains("bad value", outcome.Traceback, StringComparison.Ordinal);
    }

    [Fact]
    public void SyntaxErrorIsReportedWithLine()
    {
        ScriptOutcome outcome = Run("x = 1\ndef broken(:\n    pass\n");
        Assert.False(outcome.Succeeded);
        Assert.Contains("line 2", outcome.Traceback, StringComparison.Ordinal);
    }

    [Fact]
    public void OutSetBeforeAnErrorIsKept()
    {
        ScriptOutcome outcome = Run("OUT = ['partial']\nraise RuntimeError('stop')\n");
        Assert.False(outcome.Succeeded);
        Assert.Equal("partial", ((IList)outcome.Out!)[0]);
    }

    [Fact]
    public void InputsBecomeNativePythonValues()
    {
        var inputs = new JsonArray(1, 2.5, "text", true, null, new JsonArray(1, 2), new JsonObject { ["k"] = "v" }, 12345678901234);
        ScriptOutcome outcome = Run(
            "OUT = [type(IN).__name__, IN[0] + 1, IN[1] * 2, IN[2].upper(), IN[3], IN[4] is None, len(IN[5]), IN[6]['k'], IN[7] + 1]",
            inputs);
        Assert.True(outcome.Succeeded, outcome.Traceback);
        var list = (IList)outcome.Out!;
        Assert.Equal("list", list[0]);
        Assert.Equal(2, list[1]);
        Assert.Equal(5.0, list[2]);
        Assert.Equal("TEXT", list[3]);
        Assert.Equal(true, list[4]);
        Assert.Equal(true, list[5]);
        Assert.Equal(2, list[6]);
        Assert.Equal("v", list[7]);
        Assert.Equal("12345678901235", list[8]!.ToString());
    }

    [Fact]
    public void GlobalsAndDynamoHelpersAreAvailable()
    {
        var marker = new object();
        ScriptOutcome outcome = Run("OUT = [UnwrapElement(doc) is doc, OUT is None]", globals: new() { ["doc"] = marker });
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal(true, ((IList)outcome.Out!)[0]);
    }

    [Fact]
    public void InputIsDisabled()
    {
        ScriptOutcome outcome = Run("x = input('name?')\n");
        Assert.False(outcome.Succeeded);
        Assert.Contains("without a person at the screen", outcome.Traceback, StringComparison.Ordinal);
    }

    [Fact]
    public void ScopesDoNotLeakBetweenRuns()
    {
        Assert.True(Run("leaked = 42\n").Succeeded);
        ScriptOutcome second = Run("OUT = 'leaked' in globals()\n");
        Assert.Equal(false, second.Out);
    }

    [Fact]
    public void StandardLibraryModulesUsedByScriptsImport()
    {
        ScriptOutcome outcome = Run("import os, tempfile, math, json, re, collections\nOUT = math.sqrt(16)\n");
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal(4.0, outcome.Out);
    }

    [Fact]
    public void DotNetInteropWorks()
    {
        ScriptOutcome outcome = Run(
            "import clr\nfrom System.Collections.Generic import List\nfrom System import Uri\nl = List[int]()\nl.Add(3)\nOUT = [l.Count, Uri('http://x/').Host]\n");
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal(1, ((IList)outcome.Out!)[0]);
    }

    [Fact]
    public void StrOfDotNetEnumIsBareName()
    {
        // Dynamo scripts compare str(t.Commit()) with "Committed".
        ScriptOutcome outcome = Run("from System import DayOfWeek\nOUT = str(DayOfWeek.Monday)\n");
        Assert.Equal("Monday", outcome.Out);
    }

    [Fact]
    public void DeepRecursionBecomesRecursionErrorOnASmallStack()
    {
        ScriptOutcome? outcome = null;
        var thread = new Thread(
            () => outcome = Run("def f(n):\n    return f(n + 1)\nf(0)\n"),
            maxStackSize: 512 * 1024);
        thread.Start();
        thread.Join();
        Assert.False(outcome!.Succeeded);
        Assert.Equal("RecursionError", outcome.ErrorType);
    }

    [Fact]
    public void AllPreloadedModulesLoad() => Assert.Empty(Engine.PreloadFailures);

    [Fact]
    public void RecursionErrorCarriesAnExplanatoryNote()
    {
        ScriptOutcome outcome = Run("def f(n):\n    return f(n + 1)\nf(0)\n");
        Assert.Equal("RecursionError", outcome.ErrorType);
        Assert.Contains(outcome.Notes, n => n.Contains("Use loops instead of recursion", StringComparison.Ordinal));
    }

    [Fact]
    public void RecursionLimitIsRestoredForEachRun()
    {
        Assert.True(Run("import sys\nsys.setrecursionlimit(100000)\n").Succeeded);
        Assert.Equal(IronPythonEngine.DefaultRecursionLimit, Run("import sys\nOUT = sys.getrecursionlimit()\n").Out);
    }

    private static ScriptOutcome RunLimited(string code, double seconds, long memoryBytes = 2L * 1024 * 1024 * 1024) =>
        Engine.Execute(new ScriptRequest(code, "limited.py", new Dictionary<string, object?>(), [], new ScriptLimits(TimeSpan.FromSeconds(seconds), memoryBytes)));

    [Theory]
    [InlineData("plain loop", "while True:\n    pass\n")]
    [InlineData("module loop catching Exception", "i = 0\nwhile True:\n    try:\n        i += 1\n    except Exception:\n        pass\n")]
    [InlineData("function loop catching Exception", "def f():\n    while True:\n        try:\n            x = 1\n        except Exception:\n            pass\nf()\n")]
    public void EndlessLoopsStopAtTheTimeLimit(string shape, string code)
    {
        Assert.NotEmpty(shape);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ScriptOutcome outcome = RunLimited(code, seconds: 1);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "took " + clock.Elapsed);
        Assert.False(outcome.Succeeded);
        Assert.Equal(ScriptStop.Timeout, outcome.Stop);
        Assert.Equal("Timeout", outcome.ErrorType);
        Assert.Contains(outcome.Notes, n => n.Contains("time limit", StringComparison.Ordinal));
    }

    [Fact]
    public void MemoryGrowthStopsTheScript()
    {
        ScriptOutcome outcome = RunLimited("data = []\nwhile True:\n    data.append('x' * 100000)\n", seconds: 60, memoryBytes: 200L * 1024 * 1024);
        Assert.Equal(ScriptStop.MemoryLimit, outcome.Stop);
        Assert.False(outcome.Succeeded);
    }

    [Fact]
    public void NormalScriptIsNotStoppedAndNextRunIsUntraced()
    {
        ScriptOutcome outcome = RunLimited("s = 0\nfor i in range(100000):\n    s += i\nOUT = s\n", seconds: 30);
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal(ScriptStop.None, outcome.Stop);
        Assert.Equal("4999950000", outcome.Out!.ToString());
    }

    [Fact]
    public void ScriptCallingSysExitIsAScriptErrorNotATimeout()
    {
        ScriptOutcome outcome = RunLimited("import sys\nsys.exit(3)\n", seconds: 30);
        Assert.False(outcome.Succeeded);
        Assert.Equal(ScriptStop.None, outcome.Stop);
        Assert.Equal("SystemExit", outcome.ErrorType);
    }

    [Fact]
    public void StdoutIsTextNotBytes()
    {
        ScriptOutcome outcome = Run("import sys\nprint('Wand Ä 壁')\nOUT = type(sys.stdout).__name__\n");
        Assert.Equal("PythonOutputWriter", outcome.Out);
        Assert.Equal("Wand Ä 壁", outcome.Stdout.TrimEnd());
        Assert.DoesNotContain("\0", outcome.Stdout, StringComparison.Ordinal);
    }

    [Fact]
    public void LargeOutputIsTruncatedWithNote()
    {
        ScriptOutcome outcome = Run("for i in range(30000):\n    print('x' * 50)\n");
        Assert.True(outcome.Succeeded, outcome.Traceback);
        Assert.Equal(IronPythonEngine.MaxOutputChars, outcome.Stdout.Length);
        Assert.Contains(outcome.Notes, n => n.Contains("stdout truncated", StringComparison.Ordinal));
    }

    [Fact]
    public void StandardStreamsAreRestoredAfterRun()
    {
        Run("print('first')\n");
        ScriptOutcome second = Run("print('second')\n");
        Assert.Equal("second", second.Stdout.TrimEnd());
    }

    [Fact]
    public void FlushesOutputPrintedWithoutNewline()
    {
        ScriptOutcome outcome = Run("import sys\nsys.stdout.write('no newline')\nsys.stderr.write('err text')\n");
        Assert.Equal("no newline", outcome.Stdout);
        Assert.Equal("err text", outcome.Stderr);
    }
}
