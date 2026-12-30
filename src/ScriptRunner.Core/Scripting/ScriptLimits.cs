namespace ScriptRunner.Core.Scripting;

/// <summary>Limits enforced while a script runs.</summary>
/// <param name="Timeout">The time limit.</param>
/// <param name="MaxManagedMemoryGrowthBytes">The largest allowed growth of managed memory during the run.</param>
public sealed record ScriptLimits(TimeSpan Timeout, long MaxManagedMemoryGrowthBytes)
{
    /// <summary>Gets limits suitable for tests and tools: 5 minutes, 2 GB.</summary>
    public static ScriptLimits Default { get; } = new(TimeSpan.FromMinutes(5), 2L * 1024 * 1024 * 1024);
}
