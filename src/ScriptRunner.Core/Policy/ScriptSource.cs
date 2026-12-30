namespace ScriptRunner.Core.Policy;

/// <summary>The script text to run and where it came from.</summary>
/// <param name="Code">The script text.</param>
/// <param name="ScriptName">The name used in tracebacks.</param>
/// <param name="Path">The resolved file path, or <see langword="null"/> for inline code.</param>
/// <param name="Sha256">The SHA-256 of the script text, lowercase hex.</param>
public sealed record ScriptSource(string Code, string ScriptName, string? Path, string Sha256);
