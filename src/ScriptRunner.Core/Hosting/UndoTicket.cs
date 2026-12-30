namespace ScriptRunner.Core.Hosting;

/// <summary>The main thread's answer to an undo request.</summary>
/// <param name="Refusal">Why the undo was refused, or <see langword="null"/> when it was posted to Revit.</param>
/// <param name="Confirmation">Completes when Revit reports what was undone (only when accepted).</param>
public sealed record UndoTicket(UndoOutcome? Refusal, Task<UndoOutcome>? Confirmation);
