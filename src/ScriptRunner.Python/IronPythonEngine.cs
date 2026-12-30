using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using ScriptRunner.Core.Scripting;

namespace ScriptRunner.Python;

/// <summary>
/// IronPython 3.4 engine. One engine per add-in; a fresh scope per run, so nothing leaks between
/// runs. Must be called on one thread at a time (Revit's main thread).
/// </summary>
public sealed partial class IronPythonEngine : IScriptEngine
{
    /// <summary>Default maximum Python call depth. Raising an exception through IronPython frames costs about 7-10 KB of stack per frame; 50 is safe on half of Revit's 1 MB main-thread stack.</summary>
    public const int DefaultRecursionLimit = 50;

    /// <summary>Most characters kept from stdout and from stderr each.</summary>
    public const int MaxOutputChars = 1_000_000;

    private const string Prelude = """
        def UnwrapElement(item):
            return item

        def input(*args, **kwargs):
            raise RuntimeError("input() is not available: Script Runner runs scripts without a person at the screen.")

        OUT = None
        """;

    /// <summary>
    /// Wraps clr.AddReference once per engine: Dynamo's assemblies are not loaded. RevitServices is
    /// provided by the Python stand-in; RevitNodes, ProtoGeometry and DSCoreNodes succeed silently,
    /// and importing their namespaces later fails with an explained error.
    /// </summary>
    private const string ClrPatch = """
        import clr

        _script_runner_original_add_reference = clr.AddReference
        _script_runner_dynamo_assemblies = ("RevitServices", "RevitNodes", "ProtoGeometry", "DSCoreNodes")


        def _script_runner_loaded(name):
            import System
            for assembly in System.AppDomain.CurrentDomain.GetAssemblies():
                if assembly.GetName().Name == name:
                    return assembly
            return None


        def _script_runner_add_reference(*references):
            for reference in references:
                if isinstance(reference, str):
                    simple_name = reference.split(",")[0].strip()
                    if simple_name in _script_runner_dynamo_assemblies:
                        continue
                    # Prefer the assembly Revit already loaded (for example RevitAPI) over a
                    # by-name load, which depends on how the add-in's assemblies are bound.
                    loaded = _script_runner_loaded(simple_name)
                    if loaded is not None:
                        _script_runner_original_add_reference(loaded)
                        continue
                _script_runner_original_add_reference(reference)


        clr.AddReference = _script_runner_add_reference
        import RevitServices.Persistence
        import RevitServices.Transactions
        """;

    private const int WarmupStackBytes = 16 * 1024 * 1024;
    private const int WarmupRecursionLimit = 1000;

    private readonly ScriptEngine _engine;
    private readonly TaskCompletionSource _warmupDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<string> _preloadFailures = [];

    /// <summary>Initializes a new instance of the <see cref="IronPythonEngine"/> class.</summary>
    /// <param name="preloadAssemblies">Assemblies whose namespaces scripts can import without <c>clr.AddReference</c>.</param>
    /// <param name="recursionLimit">Maximum Python call depth.</param>
    public IronPythonEngine(IEnumerable<Assembly> preloadAssemblies, int recursionLimit = DefaultRecursionLimit)
    {
        ArgumentNullException.ThrowIfNull(preloadAssemblies);
        ArgumentOutOfRangeException.ThrowIfLessThan(recursionLimit, 20);
        _engine = IronPython.Hosting.Python.CreateEngine(new Dictionary<string, object> { ["RecursionLimit"] = recursionLimit });
        RecursionLimit = recursionLimit;

        string baseDirectory = Path.GetDirectoryName(typeof(IronPythonEngine).Assembly.Location) ?? AppContext.BaseDirectory;
        string standardLibrary = Path.Combine(baseDirectory, "lib");
        string dynamoShim = Path.Combine(baseDirectory, "shim");
        var searchPaths = new List<string> { dynamoShim };
        searchPaths.AddRange(_engine.GetSearchPaths());
        searchPaths.Add(standardLibrary);
        _engine.SetSearchPaths(searchPaths);

        foreach (Assembly assembly in preloadAssemblies)
        {
            _engine.Runtime.LoadAssembly(assembly);
        }

        Version version = typeof(IronPython.Runtime.PythonContext).Assembly.GetName().Version ?? new Version(3, 4);
        Name = "IronPython " + version.ToString(3);

        // Importing the standard library nests deeper than the run-time call limit allows, so import
        // the common modules once on a background thread with a large stack. This touches no Revit
        // API; later imports in scripts come from the module cache and stay shallow.
        var warmup = new Thread(PreloadStandardLibrary, WarmupStackBytes) { IsBackground = true, Name = "ScriptRunner IronPython warm-up" };
        warmup.Start();
    }

    /// <summary>Gets the standard-library modules imported at start-up, so scripts can import them cheaply.</summary>
    public static IReadOnlyList<string> PreloadedModules { get; } =
    [
        "os", "sys", "math", "tempfile", "json", "re", "collections", "datetime", "itertools", "functools",
        "random", "string", "shutil", "glob", "io", "time", "traceback", "copy", "csv", "uuid", "fnmatch", "textwrap",
    ];

    /// <inheritdoc/>
    public string Name { get; }

    /// <summary>Gets the maximum Python call depth.</summary>
    public int RecursionLimit { get; }

    /// <summary>Gets modules that failed to preload, with the reason (empty when all loaded).</summary>
    public IReadOnlyList<string> PreloadFailures
    {
        get
        {
            _warmupDone.Task.Wait();
            return _preloadFailures;
        }
    }

    /// <inheritdoc/>
    public ScriptOutcome Execute(ScriptRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _warmupDone.Task.Wait();
        var notes = new List<string>();
        var stdout = new PythonOutputWriter(MaxOutputChars);
        var stderr = new PythonOutputWriter(MaxOutputChars);

        ScriptScope scope = _engine.CreateScope();
        var guard = new RunGuard(_engine, request.Limits ?? ScriptLimits.Default);
        bool succeeded;
        string? traceback = null;
        string? errorType = null;
        try
        {
            // IronPython reports the RecursionLimit option but enforces it only after
            // sys.setrecursionlimit() runs; set it on every run, which also undoes a change made
            // by an earlier script (docs/ARCHITECTURE.md). Output goes to text writers so no byte
            // encoding is involved.
            scope.SetVariable("_sr_stdout", stdout);
            scope.SetVariable("_sr_stderr", stderr);
            scope.SetVariable("_sr_services", request.DynamoServices);
            _engine.CreateScriptSourceFromString(
                "import sys as _sr_sys\n_sr_sys.setrecursionlimit(" + RecursionLimit.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")\n"
                    + "_sr_sys.stdout = _sr_stdout\n_sr_sys.stderr = _sr_stderr\n"
                    + "import RevitServices._runner as _sr_runner\n_sr_runner.bind(_sr_services)\n"
                    + "del _sr_sys, _sr_stdout, _sr_stderr, _sr_runner, _sr_services\n",
                "<script_runner_prelude>",
                SourceCodeKind.Statements).Execute(scope);
            _engine.CreateScriptSourceFromString(Prelude, "<script_runner_prelude>", SourceCodeKind.Statements).Execute(scope);
            foreach (KeyValuePair<string, object?> global in request.Globals)
            {
                scope.SetVariable(global.Key, global.Value);
            }

            scope.SetVariable("IN", PythonValues.ToList(request.Inputs));
            ScriptSource source = _engine.CreateScriptSourceFromString(request.Code, request.ScriptName, SourceCodeKind.File);
            guard.Arm();
            try
            {
                source.Execute(scope);
            }
            finally
            {
                guard.Disarm();
            }

            succeeded = guard.Stop == ScriptStop.None;
        }
#pragma warning disable CA1031 // Any exception from the script is the script's error and is reported, not thrown.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            succeeded = false;
            ExceptionOperations operations = _engine.GetService<ExceptionOperations>();
            traceback = operations.FormatException(ex);
            operations.GetExceptionMessage(ex, out _, out errorType);
        }
        finally
        {
            RestoreStandardStreams();
        }

        if (guard.Stop != ScriptStop.None)
        {
            // The script may have caught and swallowed the stop with a bare except; it still counts.
            succeeded = false;
            errorType = guard.Stop == ScriptStop.Timeout ? "Timeout" : "MemoryLimit";
            traceback ??= guard.Describe();
            notes.Add(guard.Describe());
        }

        if (traceback is not null && DynamoOnlyNamespace().IsMatch(traceback))
        {
            notes.Add("Dynamo's geometry and wrapper libraries (RevitNodes: Revit.Elements, ToDSType; ProtoGeometry: "
                + "Autodesk.DesignScript; DSCore) are not available in Script Runner. Use the Revit API directly "
                + "(Autodesk.Revit.DB); RevitServices DocumentManager and TransactionManager are available.");
        }

        if (errorType == "RecursionError")
        {
            notes.Add("Python call depth is limited to " + RecursionLimit.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " levels because Revit's main thread has a small stack. Use loops instead of recursion; importing a module "
                + "that is not preloaded can also exceed the limit. Preloaded: " + string.Join(", ", PreloadedModules) + ".");
        }

        if (stdout.Truncated)
        {
            notes.Add("stdout truncated at 1,000,000 characters.");
        }

        if (stderr.Truncated)
        {
            notes.Add("stderr truncated at 1,000,000 characters.");
        }

        object? output = scope.TryGetVariable("OUT", out object? value) ? value : null;
        var globals = scope.GetItems().Select(item => (object?)item.Value).ToList();
        return new ScriptOutcome(succeeded, output, stdout.Text, stderr.Text, traceback, errorType, globals, notes, guard.Stop);
    }

    private void PreloadStandardLibrary()
    {
        try
        {
            ScriptScope scope = _engine.CreateScope();
            _engine.CreateScriptSourceFromString(
                "import sys\nsys.setrecursionlimit(" + WarmupRecursionLimit.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")\n",
                SourceCodeKind.Statements).Execute(scope);
            try
            {
                _engine.CreateScriptSourceFromString(ClrPatch, "<script_runner_clr_patch>", SourceCodeKind.Statements).Execute(_engine.CreateScope());
            }
#pragma warning disable CA1031 // Reported as a preload failure; Dynamo-style scripts then fail with the real error.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _preloadFailures.Add("RevitServices stand-in: " + ex.Message);
            }

            foreach (string module in PreloadedModules)
            {
                try
                {
                    _engine.CreateScriptSourceFromString("import " + module + "\n", SourceCodeKind.Statements).Execute(scope);
                }
#pragma warning disable CA1031 // A module that fails to preload is reported, and the script gets the real error if it imports it.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    _preloadFailures.Add(module + ": " + ex.Message);
                }
            }
        }
        finally
        {
            _warmupDone.TrySetResult();
        }
    }

    private void RestoreStandardStreams()
    {
        // Point sys.stdout/stderr back at the engine's own streams so a finished run's writers are
        // not kept alive. Runs in a fresh scope so the script cannot interfere.
        _engine.CreateScriptSourceFromString(
            "import sys\nsys.stdout = sys.__stdout__\nsys.stderr = sys.__stderr__\nimport RevitServices._runner\nRevitServices._runner.bind(None)\n",
            SourceCodeKind.Statements).Execute(_engine.CreateScope());
    }

    [GeneratedRegex(@"\bRevit\.Elements\b|DesignScript|\bDSCore\b|\bToDSType\b|\bToProtoType\b|\bRevit\.GeometryConversion\b|No module named '?Revit'?")]
    private static partial Regex DynamoOnlyNamespace();
}
