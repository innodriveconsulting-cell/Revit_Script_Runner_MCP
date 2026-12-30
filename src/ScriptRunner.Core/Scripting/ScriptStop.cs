namespace ScriptRunner.Core.Scripting;

/// <summary>Why the runner stopped a script before it finished on its own.</summary>
public enum ScriptStop
{
    /// <summary>Not stopped by the runner.</summary>
    None,

    /// <summary>The time limit was reached.</summary>
    Timeout,

    /// <summary>Managed memory grew beyond the limit.</summary>
    MemoryLimit,
}
