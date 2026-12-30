using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Policy;
using ScriptRunner.Core.Protocol;
using ScriptRunner.Core.Runs;

namespace ScriptRunner.Core.Methods;

/// <summary>
/// <c>commit_dry_run</c>: commits exactly the script, inputs, document and limits of a recent successful
/// dry run, taken from the in-memory <see cref="DryRunStore"/>, so the agent does not send the script again
/// (docs/ARCHITECTURE.md). Policy, the dry-run check and the change limit apply as for <c>run_script</c>.
/// </summary>
public sealed class CommitDryRunMethod : IRpcMethod
{
    private readonly RunScriptMethod _run;
    private readonly DryRunStore _dryRuns;

    /// <summary>Initializes a new instance of the <see cref="CommitDryRunMethod"/> class.</summary>
    /// <param name="run">The run method that executes the commit.</param>
    /// <param name="dryRuns">The store <paramref name="run"/> records dry runs in.</param>
    public CommitDryRunMethod(RunScriptMethod run, DryRunStore dryRuns)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(dryRuns);
        _run = run;
        _dryRuns = dryRuns;
    }

    /// <inheritdoc/>
    public string Name => "commit_dry_run";

    /// <inheritdoc/>
    public async Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        JsonNode? idNode = parameters["run_id"];
        if (idNode is null || idNode.GetValueKind() != JsonValueKind.String || string.IsNullOrWhiteSpace((string?)idNode))
        {
            throw new RpcException(JsonRpcErrorCodes.InvalidParams, "'run_id' is required: the runId of a successful dry run.");
        }

        string runId = ((string)idNode!).Trim();
        if (!_dryRuns.TryGet(runId, out StoredDryRun? stored))
        {
            var rejected = RunResult.Rejected(
                RunLogWriter.NewRunId(),
                "commit",
                _run.EngineName,
                "No successful dry run '" + runId + "' is kept in this Revit session. Dry runs are kept for "
                    + DryRunRegistry.Window.TotalMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " minutes, only when their status was success and not partial, only until committed, and not across a restart of Revit. Run run_script with mode dry_run again, then commit_dry_run with its runId.");
            rejected.FromDryRun = runId;
            return JsonSerializer.SerializeToNode(rejected);
        }

        JsonObject request = stored!.Parameters;
        request["mode"] = "commit";
        request["document"] = stored.DocumentTitle;
        request["fromDryRun"] = stored.RunId;
        if (parameters["queueWaitSeconds"] is JsonNode wait)
        {
            request["queueWaitSeconds"] = wait.DeepClone();
        }

        RunResult result = await _run.ExecuteAsync(request, stored, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.SerializeToNode(result);
    }
}
