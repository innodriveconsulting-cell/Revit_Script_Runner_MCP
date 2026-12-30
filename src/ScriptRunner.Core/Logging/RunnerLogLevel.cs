namespace ScriptRunner.Core.Logging;

/// <summary>Severity of a log line.</summary>
public enum RunnerLogLevel
{
    /// <summary>Detail useful when diagnosing.</summary>
    Debug,

    /// <summary>Normal operation.</summary>
    Info,

    /// <summary>Something unexpected that the runner handled.</summary>
    Warning,

    /// <summary>A failure.</summary>
    Error,
}
