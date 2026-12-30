namespace ScriptRunner.Core.Hosting;

/// <summary>How an undo request ended.</summary>
/// <param name="Undone">Whether Revit confirmed that the run's changes were undone.</param>
/// <param name="Message">What happened, or why the undo was refused.</param>
/// <param name="RunId">The run whose commit was undone, if any.</param>
public sealed record UndoOutcome(bool Undone, string Message, string? RunId);
