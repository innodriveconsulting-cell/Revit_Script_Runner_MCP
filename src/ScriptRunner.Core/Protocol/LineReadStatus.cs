namespace ScriptRunner.Core.Protocol;

/// <summary>Outcome of reading one line.</summary>
public enum LineReadStatus
{
    /// <summary>A complete line was read.</summary>
    Line,

    /// <summary>The other side closed the stream.</summary>
    EndOfStream,

    /// <summary>The line exceeded the size limit; the connection should be closed.</summary>
    TooLong,
}
