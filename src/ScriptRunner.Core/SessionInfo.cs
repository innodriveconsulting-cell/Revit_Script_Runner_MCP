using System.Text.Json.Serialization;

namespace ScriptRunner.Core;

/// <summary>Contents of a session file: how the MCP server finds and authenticates to a Revit.</summary>
/// <param name="Pid">The Revit process id.</param>
/// <param name="Pipe">The full pipe path, for example <c>\.\pipe\RevitScriptRunner-1234</c>.</param>
/// <param name="Token">The access token. Never log this value.</param>
/// <param name="RevitVersion">The Revit version, for example <c>2027</c>.</param>
/// <param name="RunnerVersion">The runner version.</param>
/// <param name="ProtocolVersion">The pipe protocol version.</param>
/// <param name="DocumentTitle">The active document title, or <see langword="null"/>.</param>
/// <param name="StartedUtc">When the listener started.</param>
public sealed record SessionInfo(
    [property: JsonPropertyName("pid")] int Pid,
    [property: JsonPropertyName("pipe")] string Pipe,
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("revitVersion")] string RevitVersion,
    [property: JsonPropertyName("runnerVersion")] string RunnerVersion,
    [property: JsonPropertyName("protocolVersion")] int ProtocolVersion,
    [property: JsonPropertyName("documentTitle")] string? DocumentTitle,
    [property: JsonPropertyName("startedUtc")] DateTimeOffset StartedUtc);
