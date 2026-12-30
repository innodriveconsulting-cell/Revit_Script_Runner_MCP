using System.Text.Json;
using System.Text.Json.Nodes;
using ScriptRunner.Core.Logging;
using ScriptRunner.Core.Security;

namespace ScriptRunner.Core.Protocol;

/// <summary>
/// Validates one JSON-RPC 2.0 request line, checks the token and dispatches it to a method.
/// Runs on background threads and never touches the Revit API.
/// </summary>
public sealed class RequestRouter
{
    private readonly TokenProvider _token;
    private readonly IRunnerLogger _logger;
    private readonly Dictionary<string, IRpcMethod> _methods;

    /// <summary>Initializes a new instance of the <see cref="RequestRouter"/> class.</summary>
    /// <param name="token">The session token.</param>
    /// <param name="methods">The available methods.</param>
    /// <param name="logger">The logger.</param>
    public RequestRouter(TokenProvider token, IEnumerable<IRpcMethod> methods, IRunnerLogger logger)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(methods);
        ArgumentNullException.ThrowIfNull(logger);
        _token = token;
        _logger = logger;
        _methods = methods.ToDictionary(m => m.Name, StringComparer.Ordinal);
    }

    /// <summary>Handles one request line and returns one response line (without newline).</summary>
    /// <param name="line">The request JSON.</param>
    /// <param name="cancellationToken">Cancelled when the listener stops.</param>
    /// <returns>The response JSON.</returns>
    public async Task<string> HandleAsync(string line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);
        JsonObject request;
        try
        {
            if (JsonNode.Parse(line) is not JsonObject parsed)
            {
                return JsonRpcMessages.Error(null, JsonRpcErrorCodes.InvalidRequest, "Request must be a JSON object.");
            }

            request = parsed;
        }
        catch (JsonException ex)
        {
            return JsonRpcMessages.Error(null, JsonRpcErrorCodes.ParseError, "Request is not valid JSON: " + ex.Message);
        }

        JsonNode? id = request["id"];
        if (request["jsonrpc"]?.GetValueKind() != JsonValueKind.String || (string?)request["jsonrpc"] != "2.0")
        {
            return JsonRpcMessages.Error(id, JsonRpcErrorCodes.InvalidRequest, "Field 'jsonrpc' must be \"2.0\".");
        }

        if (request["method"]?.GetValueKind() != JsonValueKind.String)
        {
            return JsonRpcMessages.Error(id, JsonRpcErrorCodes.InvalidRequest, "Field 'method' must be a string.");
        }

        string method = (string)request["method"]!;
        JsonObject parameters;
        switch (request["params"])
        {
            case null:
                parameters = [];
                break;
            case JsonObject obj:
                parameters = (JsonObject)obj.DeepClone();
                break;
            default:
                return JsonRpcMessages.Error(id, JsonRpcErrorCodes.InvalidRequest, "Field 'params' must be an object.");
        }

        string? auth = parameters["auth"]?.GetValueKind() == JsonValueKind.String ? (string?)parameters["auth"] : null;
        parameters.Remove("auth");
        if (!_token.Matches(auth))
        {
            _logger.Log(RunnerLogLevel.Warning, "Rejected request with missing or wrong token for method '" + method + "'.");
            return JsonRpcMessages.Error(
                id,
                JsonRpcErrorCodes.Unauthorized,
                "Unauthorized: missing or wrong token in params.auth. Read the token from this Revit's session file.");
        }

        if (!_methods.TryGetValue(method, out IRpcMethod? handler))
        {
            return JsonRpcMessages.Error(
                id,
                JsonRpcErrorCodes.MethodNotFound,
                "Unknown method '" + method + "'. Available: " + string.Join(", ", _methods.Keys.Order(StringComparer.Ordinal)) + ".");
        }

        try
        {
            JsonNode? result = await handler.InvokeAsync(parameters, cancellationToken).ConfigureAwait(false);
            return JsonRpcMessages.Success(id, result);
        }
        catch (RpcException ex)
        {
            return JsonRpcMessages.Error(id, ex.Code, ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return JsonRpcMessages.Error(id, JsonRpcErrorCodes.InternalError, "The listener is stopping; request cancelled.");
        }
#pragma warning disable CA1031 // Any failure must become a structured error for the client, never escape to Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _logger.Log(RunnerLogLevel.Error, "Method '" + method + "' failed: " + ex);
            return JsonRpcMessages.Error(
                id,
                JsonRpcErrorCodes.InternalError,
                "Internal error in method '" + method + "': " + ex.GetType().Name + ": " + ex.Message);
        }
    }
}
