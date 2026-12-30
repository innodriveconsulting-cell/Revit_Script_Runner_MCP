namespace ScriptRunner.Core.Hosting;

/// <summary>A queued job did not start because Revit stayed busy.</summary>
public sealed class QueueWaitTimeoutException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="QueueWaitTimeoutException"/> class.</summary>
    public QueueWaitTimeoutException()
        : base("Revit did not become idle in time.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="QueueWaitTimeoutException"/> class.</summary>
    /// <param name="message">The message.</param>
    public QueueWaitTimeoutException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="QueueWaitTimeoutException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public QueueWaitTimeoutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
