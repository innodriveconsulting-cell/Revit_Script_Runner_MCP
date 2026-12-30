using System.Text.Json.Nodes;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Protocol;

namespace ScriptRunner.Core.Methods;

/// <summary><c>ping</c>: answers on the background thread, so it works even while Revit is busy.</summary>
public sealed class PingMethod : IRpcMethod
{
    private readonly string _revitVersion;
    private readonly string _engineName;
    private readonly IDispatcherStatus _queue;
    private readonly ConfigLoader _config;
    private readonly RunnerState _state;

    /// <summary>Initializes a new instance of the <see cref="PingMethod"/> class.</summary>
    /// <param name="revitVersion">The Revit version.</param>
    /// <param name="engineName">The script engine name.</param>
    /// <param name="queue">The queue status.</param>
    /// <param name="config">The configuration loader.</param>
    /// <param name="state">Values published by the add-in; a private instance when omitted.</param>
    public PingMethod(string revitVersion, string engineName, IDispatcherStatus queue, ConfigLoader config, RunnerState? state = null)
    {
        _state = state ?? new RunnerState();
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
        ArgumentNullException.ThrowIfNull(revitVersion);
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(engineName);
        _revitVersion = revitVersion;
        _engineName = engineName;
        _queue = queue;
    }

    /// <inheritdoc/>
    public string Name => "ping";

    /// <inheritdoc/>
    public Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken)
    {
        RunnerConfig config = _config.Load(out string? configError);
        JsonNode result = new JsonObject
        {
            ["config"] = configError ?? ConfigLoader.Describe(config),
            ["configFile"] = _config.FilePath,
            ["requireDryRunBeforeCommit"] = config.RequireDryRunBeforeCommit,
            ["runnerVersion"] = RunnerInfo.Version,
            ["protocolVersion"] = RunnerInfo.ProtocolVersion,
            ["revitVersion"] = _revitVersion,
            ["engine"] = _engineName,
            ["state"] = _queue.IsBusy ? "busy" : "idle",
            ["pendingJobs"] = _queue.PendingCount,
            ["pid"] = Environment.ProcessId,
            ["unsavedRunnerCommits"] = _state.UnsavedRunnerCommits,
        };
        if (configError is null && !config.RequireDryRunBeforeCommit)
        {
            // Say so when commits need no prior dry run.
            result["configHint"] = "Open settings: a commit needs no prior dry run. For real project models, ask the user to install the "
                + "'model work' preset (docs/config.model-work.json in the runner repository).";
        }

        return Task.FromResult<JsonNode?>(result);
    }
}
