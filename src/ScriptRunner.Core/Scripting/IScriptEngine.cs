namespace ScriptRunner.Core.Scripting;

/// <summary>Runs one script. Implementations are called on Revit's main thread.</summary>
public interface IScriptEngine
{
    /// <summary>Gets the engine name and version, for example <c>IronPython 3.4.2</c>.</summary>
    string Name { get; }

    /// <summary>Runs a script and returns everything it produced. Never throws for script errors.</summary>
    /// <param name="request">The script and its globals.</param>
    /// <returns>The outcome.</returns>
    ScriptOutcome Execute(ScriptRequest request);
}
