using System.Diagnostics;
using System.Globalization;

namespace ScriptRunner.Core.Logging;

/// <summary>Writes structured lines to <c>logs\addin-yyyyMMdd.log</c>. Thread-safe.</summary>
public sealed class FileRunnerLogger : IRunnerLogger
{
    private readonly string _directory;
    private readonly Lock _gate = new();

    /// <summary>Initializes a new instance of the <see cref="FileRunnerLogger"/> class.</summary>
    /// <param name="directory">The log folder; created when missing.</param>
    public FileRunnerLogger(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <inheritdoc/>
    public void Log(RunnerLogLevel level, string message, string? runId = null)
    {
        DateTime now = DateTime.UtcNow;
        string line = string.Format(
            CultureInfo.InvariantCulture,
            "{0:yyyy-MM-ddTHH:mm:ss.fffZ}\t{1}\t{2}\t{3}{4}",
            now,
            level.ToString().ToUpperInvariant(),
            runId ?? "-",
            message.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " | ", StringComparison.Ordinal),
            Environment.NewLine);
        string path = Path.Combine(_directory, "addin-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");

        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                File.AppendAllText(path, line);
            }
            catch (IOException ex)
            {
                // The log file is the last place errors can go; fall back to the debugger output.
                Trace.WriteLine("ScriptRunner log write failed: " + ex.Message + " :: " + line);
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.WriteLine("ScriptRunner log write failed: " + ex.Message + " :: " + line);
            }
        }
    }
}
