using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Hosting;
using ScriptRunner.Core.Protocol;

namespace ScriptRunner.Core.Methods;

/// <summary><c>list_documents</c>: lists open documents; runs on Revit's main thread through the queue.</summary>
public sealed class ListDocumentsMethod : IRpcMethod
{
    private const double DefaultWaitSeconds = 10;
    private const double MaxWaitSeconds = 300;
    private readonly IMainThreadDispatcher<IRevitHost> _queue;

    /// <summary>Initializes a new instance of the <see cref="ListDocumentsMethod"/> class.</summary>
    /// <param name="queue">The main-thread dispatcher.</param>
    public ListDocumentsMethod(IMainThreadDispatcher<IRevitHost> queue)
    {
        ArgumentNullException.ThrowIfNull(queue);
        _queue = queue;
    }

    /// <inheritdoc/>
    public string Name => "list_documents";

    /// <inheritdoc/>
    public async Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        double waitSeconds = DefaultWaitSeconds;
        JsonNode? waitNode = parameters["waitSeconds"];
        if (waitNode is not null)
        {
            if (waitNode.GetValueKind() != JsonValueKind.Number)
            {
                throw new RpcException(JsonRpcErrorCodes.InvalidParams, "'waitSeconds' must be a number of seconds.");
            }

            waitSeconds = waitNode.GetValue<double>();
            if (waitSeconds is <= 0 or > MaxWaitSeconds)
            {
                throw new RpcException(
                    JsonRpcErrorCodes.InvalidParams,
                    "'waitSeconds' must be greater than 0 and at most " + MaxWaitSeconds.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }

        IReadOnlyList<DocumentInfo> documents;
        try
        {
            documents = await _queue.InvokeAsync(host => host.GetOpenDocuments(), TimeSpan.FromSeconds(waitSeconds), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (QueueWaitTimeoutException ex)
        {
            throw new RpcException(JsonRpcErrorCodes.RevitBusy, "Revit busy: " + ex.Message);
        }

        return new JsonObject { ["documents"] = JsonSerializer.SerializeToNode(documents) };
    }
}
