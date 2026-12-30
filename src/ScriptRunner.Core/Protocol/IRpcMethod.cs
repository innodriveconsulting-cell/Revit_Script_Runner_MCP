using System.Text.Json.Nodes;

namespace ScriptRunner.Core.Protocol;

/// <summary>One JSON-RPC method exposed on the pipe.</summary>
public interface IRpcMethod
{
    /// <summary>Gets the method name, for example <c>ping</c>.</summary>
    string Name { get; }

    /// <summary>Runs the method. Throw <see cref="RpcException"/> for client-visible errors.</summary>
    /// <param name="parameters">The parameters, with the token already removed.</param>
    /// <param name="cancellationToken">Cancelled when the listener stops.</param>
    /// <returns>The JSON result.</returns>
    Task<JsonNode?> InvokeAsync(JsonObject parameters, CancellationToken cancellationToken);
}
