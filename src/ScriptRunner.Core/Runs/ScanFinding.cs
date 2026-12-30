namespace ScriptRunner.Core.Runs;

/// <summary>One finding of <see cref="ScriptPreScanner"/>.</summary>
/// <param name="Line">The 1-based line number.</param>
/// <param name="Blocking">Whether the run is refused because of it.</param>
/// <param name="Message">What was found and what to do.</param>
/// <param name="Source">The matched source line, quoted in the note.</param>
/// <param name="Informational">A note rather than a warning.</param>
public sealed record ScanFinding(int Line, bool Blocking, string Message, string? Source = null, bool Informational = false);
