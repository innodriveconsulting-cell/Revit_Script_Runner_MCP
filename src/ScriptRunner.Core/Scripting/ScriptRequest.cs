using System.Text.Json.Nodes;

namespace ScriptRunner.Core.Scripting;

/// <summary>A script to run with its globals.</summary>
/// <param name="Code">The Python source.</param>
/// <param name="ScriptName">The name shown in tracebacks, for example <c>create_pipe.py</c>.</param>
/// <param name="Globals">Host objects to expose as globals (for example <c>doc</c>, <c>uiapp</c>).</param>
/// <param name="Inputs">The call's <c>inputs</c>, exposed as the list <c>IN</c>.</param>
/// <param name="Limits">Time and memory limits, or <see langword="null"/> for <see cref="ScriptLimits.Default"/>.</param>
/// <param name="DynamoServices">
/// The object behind the RevitServices stand-in (DocumentManager, TransactionManager), or
/// <see langword="null"/> outside Revit. It must expose CurrentDBDocument, CurrentUIDocument,
/// CurrentUIApplication, EnsureInTransaction, TransactionTaskDone and ForceCloseTransaction.
/// </param>
public sealed record ScriptRequest(
    string Code,
    string ScriptName,
    IReadOnlyDictionary<string, object?> Globals,
    JsonArray Inputs,
    ScriptLimits? Limits = null,
    object? DynamoServices = null);
