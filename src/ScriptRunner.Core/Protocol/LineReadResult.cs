namespace ScriptRunner.Core.Protocol;

/// <summary>Result of <see cref="LineReader.ReadLineAsync"/>.</summary>
/// <param name="Status">The outcome.</param>
/// <param name="Line">The line text without the newline, when <paramref name="Status"/> is <see cref="LineReadStatus.Line"/>.</param>
public readonly record struct LineReadResult(LineReadStatus Status, string? Line);
