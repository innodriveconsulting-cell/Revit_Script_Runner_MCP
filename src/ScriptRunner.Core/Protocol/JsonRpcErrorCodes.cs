namespace ScriptRunner.Core.Protocol;

/// <summary>JSON-RPC 2.0 error codes used by the runner.</summary>
public static class JsonRpcErrorCodes
{
    /// <summary>The request line is not valid JSON.</summary>
    public const int ParseError = -32700;

    /// <summary>The JSON is not a valid JSON-RPC 2.0 request, or the line is too long.</summary>
    public const int InvalidRequest = -32600;

    /// <summary>The method does not exist.</summary>
    public const int MethodNotFound = -32601;

    /// <summary>The parameters are invalid.</summary>
    public const int InvalidParams = -32602;

    /// <summary>An unexpected error inside the runner.</summary>
    public const int InternalError = -32603;

    /// <summary>The token is missing or wrong.</summary>
    public const int Unauthorized = -32001;

    /// <summary>Revit did not become idle within the queue wait time.</summary>
    public const int RevitBusy = -32002;
}
