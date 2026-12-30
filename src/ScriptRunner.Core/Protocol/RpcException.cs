namespace ScriptRunner.Core.Protocol;

/// <summary>An error that is returned to the client as a JSON-RPC error object.</summary>
public sealed class RpcException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="RpcException"/> class.</summary>
    public RpcException()
        : this(JsonRpcErrorCodes.InternalError, "Internal error.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RpcException"/> class.</summary>
    /// <param name="message">The message.</param>
    public RpcException(string message)
        : this(JsonRpcErrorCodes.InternalError, message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="RpcException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public RpcException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = JsonRpcErrorCodes.InternalError;
    }

    /// <summary>Initializes a new instance of the <see cref="RpcException"/> class.</summary>
    /// <param name="code">The JSON-RPC error code.</param>
    /// <param name="message">A specific, actionable message.</param>
    public RpcException(int code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Gets the JSON-RPC error code.</summary>
    public int Code { get; }
}
