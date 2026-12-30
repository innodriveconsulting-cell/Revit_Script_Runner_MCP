namespace ScriptRunner.Core;

/// <summary>
/// File locations used by the runner. Defaults to <c>%LOCALAPPDATA%\RevitScriptRunner</c>;
/// the <see cref="HomeOverrideVariable"/> environment variable overrides the root (tests, dev host).
/// </summary>
public sealed class RunnerPaths
{
    /// <summary>Environment variable that overrides the root folder.</summary>
    public const string HomeOverrideVariable = "REVIT_SCRIPT_RUNNER_HOME";

    /// <summary>Initializes a new instance of the <see cref="RunnerPaths"/> class.</summary>
    /// <param name="root">The root folder.</param>
    public RunnerPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = Path.GetFullPath(root);
    }

    /// <summary>Gets the root folder.</summary>
    public string Root { get; }

    /// <summary>Gets the folder holding one session file per running Revit.</summary>
    public string SessionsDirectory => Path.Combine(Root, "sessions");

    /// <summary>Gets the folder holding one sub-folder per script run.</summary>
    public string RunsDirectory => Path.Combine(Root, "runs");

    /// <summary>Gets the folder holding the add-in's structured logs.</summary>
    public string LogsDirectory => Path.Combine(Root, "logs");

    /// <summary>Gets the path of the safety configuration file.</summary>
    public string ConfigFile => Path.Combine(Root, "config.json");

    /// <summary>Creates paths from the environment: the override variable, else LocalApplicationData.</summary>
    /// <returns>The resolved paths.</returns>
    public static RunnerPaths FromEnvironment()
    {
        string? overrideRoot = Environment.GetEnvironmentVariable(HomeOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overrideRoot))
        {
            return new RunnerPaths(overrideRoot);
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new RunnerPaths(Path.Combine(localAppData, "RevitScriptRunner"));
    }

    /// <summary>Gets the session file path for a process.</summary>
    /// <param name="processId">The Revit process id.</param>
    /// <returns>The session file path.</returns>
    public string SessionFile(int processId) =>
        Path.Combine(SessionsDirectory, processId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");
}
