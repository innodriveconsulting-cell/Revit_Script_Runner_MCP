using System.Text.Json.Nodes;

namespace ScriptRunner.Core.Protocol;

/// <summary>Builds JSON-RPC 2.0 response lines.</summary>
public static class JsonRpcMessages
{
    /// <summary>Builds a success response.</summary>
    /// <param name="id">The request id (string, number or null).</param>
    /// <param name="result">The result.</param>
    /// <returns>The response as compact JSON (no trailing newline).</returns>
    public static string Success(JsonNode? id, JsonNode? result) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["result"] = result,
        }.ToJsonString();

    /// <summary>Builds an error response.</summary>
    /// <param name="id">The request id, or null when unknown.</param>
    /// <param name="code">The error code.</param>
    /// <param name="message">The message.</param>
    /// <returns>The response as compact JSON (no trailing newline).</returns>
    public static string Error(JsonNode? id, int code, string message) =>
        new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id?.DeepClone(),
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        }.ToJsonString();
}
