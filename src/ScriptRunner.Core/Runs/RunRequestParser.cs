using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Protocol;

namespace ScriptRunner.Core.Runs;

/// <summary>Validates <c>run_script</c> parameters. Malformed input is an RPC error; policy refusals are rejected results.</summary>
public static class RunRequestParser
{
    /// <summary>Default time limit in seconds (capped by maxRunSeconds).</summary>
    public const int DefaultTimeoutSeconds = 300;

    /// <summary>Largest time limit the protocol accepts in seconds.</summary>
    public const int MaxTimeoutSeconds = 86400;

    /// <summary>Default memory-growth limit in megabytes (capped by maxMemoryGrowthMb).</summary>
    public const int DefaultMaxMemoryMegabytes = 2048;

    /// <summary>Parses parameters with default configuration.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="runId">The run id.</param>
    /// <param name="rejection">Set when refused by policy.</param>
    /// <returns>The request, or <see langword="null"/> when refused.</returns>
    public static RunRequest? Parse(JsonObject parameters, string runId, out string? rejection) =>
        Parse(parameters, runId, new RunnerConfig(), out rejection);

    /// <summary>Parses parameters into a request, or returns the reason the run must be rejected.</summary>
    /// <param name="parameters">The JSON-RPC parameters (token already removed).</param>
    /// <param name="runId">The new run id.</param>
    /// <param name="config">The configuration.</param>
    /// <param name="rejection">Set when the run is refused by policy.</param>
    /// <returns>The request, or <see langword="null"/> when <paramref name="rejection"/> is set.</returns>
    /// <exception cref="RpcException">The parameters are malformed.</exception>
    public static RunRequest? Parse(JsonObject parameters, string runId, RunnerConfig config, out string? rejection)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(config);
        rejection = null;

        string? code = OptionalString(parameters, "code");
        string? path = OptionalString(parameters, "path");
        if ((code is null) == (path is null))
        {
            throw new RpcException(JsonRpcErrorCodes.InvalidParams, "Send exactly one of 'code' (script text) or 'path' (script file).");
        }

        RunMode mode = OptionalString(parameters, "mode") switch
        {
            "dry_run" => RunMode.DryRun,
            "commit" => RunMode.Commit,
            null => throw new RpcException(JsonRpcErrorCodes.InvalidParams, "'mode' is required: \"dry_run\" or \"commit\"."),
            string other => throw new RpcException(JsonRpcErrorCodes.InvalidParams, "'mode' must be \"dry_run\" or \"commit\", not \"" + other + "\"."),
        };

        int? timeout = OptionalInt(parameters, "timeout_s", 1, MaxTimeoutSeconds);
        int? memory = OptionalInt(parameters, "max_memory_mb", 64, 16384);
        JsonArray inputs = parameters["inputs"] switch
        {
            null => [],
            JsonArray array => (JsonArray)array.DeepClone(),
            _ => throw new RpcException(JsonRpcErrorCodes.InvalidParams, "'inputs' must be a list; it becomes IN in the script."),
        };
        string? document = OptionalString(parameters, "document");
        string? scriptName = OptionalString(parameters, "script_name");

        // Limits above the config maximum are lowered to it with a note, not refused.
        var preRunNotes = new List<string>();
        int timeoutSeconds = timeout ?? Math.Min(DefaultTimeoutSeconds, config.MaxRunSeconds);
        if (timeoutSeconds > config.MaxRunSeconds)
        {
            preRunNotes.Add("timeout_s " + timeoutSeconds.ToString(CultureInfo.InvariantCulture) + " was lowered to the config limit "
                + "(maxRunSeconds: " + config.MaxRunSeconds.ToString(CultureInfo.InvariantCulture) + ").");
            timeoutSeconds = config.MaxRunSeconds;
        }

        int memoryMegabytes = memory ?? Math.Min(DefaultMaxMemoryMegabytes, config.MaxMemoryGrowthMb);
        if (memoryMegabytes > config.MaxMemoryGrowthMb)
        {
            preRunNotes.Add("max_memory_mb " + memoryMegabytes.ToString(CultureInfo.InvariantCulture) + " was lowered to the config limit "
                + "(maxMemoryGrowthMb: " + config.MaxMemoryGrowthMb.ToString(CultureInfo.InvariantCulture) + ").");
            memoryMegabytes = config.MaxMemoryGrowthMb;
        }

        ScriptSource? source = ScriptSourceResolver.Resolve(code, path, scriptName, config, out rejection);
        if (source is null)
        {
            return null;
        }

        IReadOnlyList<ScanFinding> findings = ScriptPreScanner.Scan(source.Code);
        if (findings.Any(f => f.Blocking))
        {
            rejection = string.Join(" ", findings.Where(f => f.Blocking).Select(ScriptPreScanner.Describe));
            return null;
        }

        return new RunRequest(runId, source.Code, source.ScriptName, inputs, mode, timeoutSeconds, document, memoryMegabytes)
        {
            ScanWarnings = preRunNotes.Concat(findings.Select(ScriptPreScanner.Describe)).ToList(),
            ScriptSha256 = source.Sha256,
            ScriptPath = source.Path,
            Policy = RunPolicy.From(config),
        };
    }

    private static string? OptionalString(JsonObject parameters, string name)
    {
        JsonNode? node = parameters[name];
        if (node is null)
        {
            return null;
        }

        if (node.GetValueKind() != JsonValueKind.String)
        {
            throw new RpcException(JsonRpcErrorCodes.InvalidParams, "'" + name + "' must be a string.");
        }

        return (string?)node;
    }

    private static int? OptionalInt(JsonObject parameters, string name, int min, int max)
    {
        JsonNode? node = parameters[name];
        if (node is null)
        {
            return null;
        }

        if (node.GetValueKind() != JsonValueKind.Number || !node.AsValue().TryGetValue(out int value) || value < min || value > max)
        {
            throw new RpcException(
                JsonRpcErrorCodes.InvalidParams,
                "'" + name + "' must be a whole number from " + min.ToString(CultureInfo.InvariantCulture) + " to " + max.ToString(CultureInfo.InvariantCulture) + ".");
        }

        return value;
    }
}
