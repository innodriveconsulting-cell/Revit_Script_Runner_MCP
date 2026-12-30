using System.Globalization;
using System.Text.Json;

namespace ScriptRunner.Core.Policy;

/// <summary>Reads and validates <c>config.json</c>. Read for every run, so edits apply without restarting Revit.</summary>
public sealed class ConfigLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    private readonly string _path;

    /// <summary>Initializes a new instance of the <see cref="ConfigLoader"/> class.</summary>
    /// <param name="path">The config file path.</param>
    public ConfigLoader(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    /// <summary>Gets the config file path.</summary>
    public string FilePath => _path;

    /// <summary>Loads the configuration.</summary>
    /// <param name="error">Set to a specific message when the file exists but is invalid.</param>
    /// <returns>The configuration (defaults when the file is missing or invalid).</returns>
    public RunnerConfig Load(out string? error)
    {
        error = null;
        if (!File.Exists(_path))
        {
            return new RunnerConfig();
        }

        RunnerConfig? config;
        try
        {
            config = JsonSerializer.Deserialize<RunnerConfig>(File.ReadAllText(_path), Options);
        }
        catch (JsonException ex)
        {
            error = "config.json is invalid (" + ex.Message + "). Fix " + _path + "; runs are refused until then.";
            return new RunnerConfig();
        }
        catch (IOException ex)
        {
            error = "config.json could not be read (" + ex.Message + ").";
            return new RunnerConfig();
        }

        config ??= new RunnerConfig();
        error = Validate(config);
        return config;
    }

    private static string? Validate(RunnerConfig config)
    {
        var problems = new List<string>();
        if (config.MaxRunSeconds is < 1 or > 86400)
        {
            problems.Add("maxRunSeconds must be 1 to 86400");
        }

        if (config.QueueWaitSeconds is < 1 or > 600)
        {
            problems.Add("queueWaitSeconds must be 1 to 600");
        }

        if (config.MaxChangedElements < 1)
        {
            problems.Add("maxChangedElements must be at least 1");
        }

        if (config.MaxListedChanges is < 0 or > 10000)
        {
            problems.Add("maxListedChanges must be 0 to 10000");
        }

        if (config.MaxMemoryGrowthMb is < 64 or > 16384)
        {
            problems.Add("maxMemoryGrowthMb must be 64 to 16384");
        }

        foreach (string folder in config.AllowedScriptFolders)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
            {
                problems.Add("allowedScriptFolders entry '" + folder + "' must be a full path such as C:\\Scripts");
            }
        }

        return problems.Count == 0
            ? null
            : "config.json is invalid: " + string.Join("; ", problems) + ". Runs are refused until it is fixed.";
    }

    /// <summary>Formats the active settings for <c>ping</c>.</summary>
    /// <param name="config">The configuration.</param>
    /// <returns>A short description.</returns>
    public static string Describe(RunnerConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return string.Format(
            CultureInfo.InvariantCulture,
            "inline code {0}; {1} allowed folder(s); {2} blocked pattern(s); maxRunSeconds {3}; dry run before commit {4}",
            config.AllowInlineCode ? "allowed" : "off",
            config.AllowedScriptFolders.Count,
            config.BlockedDocumentTitlePatterns.Count,
            config.MaxRunSeconds,
            config.RequireDryRunBeforeCommit ? "required" : "optional");
    }
}
