namespace ScriptRunner.Core.Logging;

/// <summary>Structured logger: timestamp, level, optional run id, message. Never pass the token.</summary>
public interface IRunnerLogger
{
    /// <summary>Writes one log line.</summary>
    /// <param name="level">The severity.</param>
    /// <param name="message">The message.</param>
    /// <param name="runId">The run id, when the line belongs to a run.</param>
    void Log(RunnerLogLevel level, string message, string? runId = null);
}
