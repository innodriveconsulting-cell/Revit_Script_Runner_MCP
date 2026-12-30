using System.Reflection;

namespace ScriptRunner.Core;

/// <summary>Version and protocol constants shared by the add-in and the MCP server.</summary>
public static class RunnerInfo
{
    /// <summary>Version of the pipe message format. The MCP server refuses a different value.</summary>
    public const int ProtocolVersion = 3;

    /// <summary>Largest accepted request line, in bytes (2 MB).</summary>
    public const int MaxRequestBytes = 2 * 1024 * 1024;

    /// <summary>Name prefix of the named pipe; the Revit process id is appended.</summary>
    public const string PipeNamePrefix = "RevitScriptRunner-";

    /// <summary>Gets the product version, for example <c>0.1.0</c>.</summary>
    public static string Version { get; } = ReadVersion();

    /// <summary>Gets the pipe name (without the <c>\\.\pipe\</c> prefix) for a process.</summary>
    /// <param name="processId">The Revit process id.</param>
    /// <returns>The pipe name.</returns>
    public static string PipeName(int processId) => PipeNamePrefix + processId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string ReadVersion()
    {
        string? informational = typeof(RunnerInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(informational))
        {
            return typeof(RunnerInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        }

        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? informational[..plus] : informational;
    }
}
