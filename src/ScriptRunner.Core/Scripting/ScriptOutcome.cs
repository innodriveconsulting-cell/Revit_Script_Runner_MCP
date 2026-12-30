namespace ScriptRunner.Core.Scripting;

/// <summary>What a script produced.</summary>
/// <param name="Succeeded">Whether the script ran to the end without an exception.</param>
/// <param name="Out">The final value of <c>OUT</c> (engine object; serialised by the host).</param>
/// <param name="Stdout">Captured standard output.</param>
/// <param name="Stderr">Captured standard error.</param>
/// <param name="Traceback">The formatted traceback with script line numbers, or <see langword="null"/>.</param>
/// <param name="ErrorType">The exception type name, or <see langword="null"/>.</param>
/// <param name="GlobalValues">Values left in the script's global scope (used to find open transactions).</param>
/// <param name="Notes">Engine notes, for example output truncation.</param>
/// <param name="Stop">Why the runner stopped the script, if it did.</param>
public sealed record ScriptOutcome(
    bool Succeeded,
    object? Out,
    string Stdout,
    string Stderr,
    string? Traceback,
    string? ErrorType,
    IReadOnlyList<object?> GlobalValues,
    IReadOnlyList<string> Notes,
    ScriptStop Stop = ScriptStop.None);
