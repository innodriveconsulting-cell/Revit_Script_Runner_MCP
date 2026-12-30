using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ScriptRunner.Core.Runs;

/// <summary>
/// Writes one folder per run: <c>runs\yyyyMMdd-HHmmss-runId\</c> with <c>script.py</c>,
/// <c>request.json</c> (never the token), <c>result.json</c> and, when anything changed,
/// <c>changes_full.json</c> with every changed id.
/// </summary>
public sealed class RunLogWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly RunnerPaths _paths;

    /// <summary>Initializes a new instance of the <see cref="RunLogWriter"/> class.</summary>
    /// <param name="paths">The runner paths.</param>
    public RunLogWriter(RunnerPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
    }

    /// <summary>Creates a new run id: 12 lowercase hex characters.</summary>
    /// <returns>The id.</returns>
    public static string NewRunId() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>Writes the run folder.</summary>
    /// <param name="startedUtc">When the run was received.</param>
    /// <param name="runId">The run id.</param>
    /// <param name="code">The script text, or <see langword="null"/> when none was sent.</param>
    /// <param name="parameters">The request parameters; <c>auth</c> and <c>code</c> are left out.</param>
    /// <param name="result">The result.</param>
    /// <param name="scriptPath">The resolved script file, for path runs.</param>
    /// <param name="scriptSha256">The SHA-256 of the script text.</param>
    /// <returns>The folder path.</returns>
    public string Write(DateTimeOffset startedUtc, string runId, string? code, JsonObject parameters, RunResult result, string? scriptPath = null, string? scriptSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(result);
        string folder = Path.Combine(
            _paths.RunsDirectory,
            startedUtc.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + runId);
        Directory.CreateDirectory(folder);

        if (code is not null)
        {
            File.WriteAllText(Path.Combine(folder, "script.py"), code);
        }

        var request = (JsonObject)parameters.DeepClone();
        request.Remove("auth");
        request.Remove("code");
        request["runId"] = runId;
        request["receivedUtc"] = startedUtc.ToString("O", CultureInfo.InvariantCulture);
        if (scriptPath is not null)
        {
            request["resolvedPath"] = scriptPath;
        }

        if (scriptSha256 is not null)
        {
            request["scriptSha256"] = scriptSha256;
        }
        File.WriteAllText(Path.Combine(folder, "request.json"), request.ToJsonString(JsonOptions));
        File.WriteAllText(Path.Combine(folder, "result.json"), JsonSerializer.Serialize(result, JsonOptions));
        if (result.Changes.Full is not null)
        {
            File.WriteAllText(Path.Combine(folder, "changes_full.json"), JsonSerializer.Serialize(result.Changes.Full, JsonOptions));
        }
        return folder;
    }
}
