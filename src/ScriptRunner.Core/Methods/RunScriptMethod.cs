using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Logging;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Protocol;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Methods;

/// <summary><c>run_script</c>: validates, queues the run for Revit's main thread, and logs it.</summary>
public sealed class RunScriptMethod : IRpcMethod
{
    private readonly IMainThreadDispatcher<IRevitHost> _dispatcher;
    private readonly ConfigLoader _config;
    private readonly RunLogWriter _log;
    private readonly IRunnerLogger _logger;
    private readonly string _engineName;
    private readonly DryRunStore _dryRuns;

    /// <summary>Initializes a new instance of the <see cref="RunScriptMethod"/> class.</summary>
    /// <param name="dispatcher">The main-thread dispatcher.</param>
    /// <param name="log">The run log writer.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="engineName">The engine name, for rejected results.</param>
    /// <param name="config">The configuration loader (read for every run).</param>
    /// <param name="dryRuns">Successful dry runs kept for <c>commit_dry_run</c>; a private store when omitted.</param>
    public RunScriptMethod(IMainThreadDispatcher<IRevitHost> dispatcher, RunLogWriter log, IRunnerLogger logger, string engineName, ConfigLoader config, DryRunStore? dryRuns = null)
    {
        _dryRuns = dryRuns ?? new DryRunStore();
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(engineName);
        _dispatcher = dispatcher;
        _log = log;
        _logger = logger;
        _engineName = engineName;
    }

    /// <inheritdoc/>
    public string Name => "run_script";

    /// <summary>Gets the engine name, for rejected results.</summary>
    internal string EngineName => _engineName;

    /// <inheritdoc/>
    public async Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        RunResult result = await ExecuteAsync(parameters, null, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.SerializeToNode(result);
    }

    /// <summary>Validates, runs and logs one request. Successful dry runs are kept for <c>commit_dry_run</c>.</summary>
    /// <param name="parameters">The request parameters.</param>
    /// <param name="fromDryRun">The dry run being committed, or <see langword="null"/> for a plain run.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The result.</returns>
    internal async Task<RunResult> ExecuteAsync(JsonObject parameters, StoredDryRun? fromDryRun, CancellationToken cancellationToken)
    {
        DateTimeOffset received = DateTimeOffset.UtcNow;
        string runId = RunLogWriter.NewRunId();
        RunnerConfig config = _config.Load(out string? configError);
        string? rejection = configError;
        RunRequest? request = configError is null ? RunRequestParser.Parse(parameters, runId, config, out rejection) : null;
        string modeName = (string?)parameters["mode"] ?? "dry_run";
        double queueWait = parameters["queueWaitSeconds"]?.GetValueKind() == JsonValueKind.Number
            ? Math.Clamp(parameters["queueWaitSeconds"]!.GetValue<double>(), 1, config.QueueWaitSeconds)
            : config.QueueWaitSeconds;

        if (request is not null && fromDryRun is not null && !string.Equals(request.ScriptSha256, fromDryRun.ScriptSha256, StringComparison.Ordinal))
        {
            rejection = "The script file changed since dry run " + fromDryRun.RunId + " (its SHA-256 differs), so it is not what was "
                + "checked. Run a new dry run, then commit that.";
            request = null;
        }

        if (request is not null && fromDryRun is not null)
        {
            request = request with { KnownDeleted = fromDryRun.KnownDeleted };
        }

        RunResult result;
        if (request is null)
        {
            result = RunResult.Rejected(runId, modeName, _engineName, rejection!);
        }
        else
        {
            _logger.Log(RunnerLogLevel.Info, "Run queued: mode=" + request.ModeName + ", script=" + request.ScriptName + ".", runId);
            var clock = Stopwatch.StartNew();
            try
            {
                result = await _dispatcher.InvokeAsync(host => host.RunScript(request), TimeSpan.FromSeconds(queueWait), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (QueueWaitTimeoutException ex)
            {
                result = RunResult.Rejected(runId, modeName, _engineName, "Revit busy: " + ex.Message + " Nothing was run.");
            }

            result.DurationMs = result.DurationMs > 0 ? result.DurationMs : clock.ElapsedMilliseconds;
            KeepOrForgetDryRun(parameters, request, result, fromDryRun);
        }

        if (fromDryRun is not null)
        {
            result.FromDryRun = fromDryRun.RunId;
        }

        _logger.Log(
            RunnerLogLevel.Info,
            "Run finished: status=" + result.Status + ", committed=" + result.Committed.ToString(CultureInfo.InvariantCulture)
                + ", durationMs=" + result.DurationMs.ToString(CultureInfo.InvariantCulture) + ".",
            runId);
        try
        {
            _log.Write(received, runId, request?.Code ?? (string?)parameters["code"], parameters, result, request?.ScriptPath, request?.ScriptSha256);
        }
        catch (IOException ex)
        {
            _logger.Log(RunnerLogLevel.Error, "Could not write the run log: " + ex.Message, runId);
            result.Notes.Add("The run log could not be written: " + ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.Log(RunnerLogLevel.Error, "Could not write the run log: " + ex.Message, runId);
            result.Notes.Add("The run log could not be written: " + ex.Message);
        }

        return result;
    }

    private void KeepOrForgetDryRun(JsonObject parameters, RunRequest request, RunResult result, StoredDryRun? fromDryRun)
    {
        if (request.Mode == RunMode.DryRun && result.Status == RunStatus.Success && !result.Partial && result.Document is not null)
        {
            _dryRuns.Record(result.RunId, parameters, request.ScriptSha256, result.Document.Title, result.Changes.KnownDeleted);
        }
        else if (fromDryRun is not null && result.Committed)
        {
            _dryRuns.Remove(fromDryRun.RunId);
        }
    }
}
