using System.Security.Cryptography;
using System.Text;

namespace ScriptRunner.Core.Policy;

/// <summary>
/// Applies the inline-code and allowed-folder rules (docs/ARCHITECTURE.md) and loads
/// the script text. A path must be fully qualified, end in <c>.py</c>, and resolve (after <c>..</c>
/// and links) to a file inside one of the allowed folders.
/// </summary>
public static class ScriptSourceResolver
{
    /// <summary>Largest script file accepted, in bytes.</summary>
    public const int MaxScriptBytes = 2 * 1024 * 1024;

    /// <summary>Resolves the script to run.</summary>
    /// <param name="code">Inline script text, or <see langword="null"/>.</param>
    /// <param name="path">Script file path, or <see langword="null"/>.</param>
    /// <param name="scriptName">The caller's script name for inline code, or <see langword="null"/>.</param>
    /// <param name="config">The configuration.</param>
    /// <param name="rejection">Set when the rules refuse the script.</param>
    /// <returns>The source, or <see langword="null"/> when refused.</returns>
    public static ScriptSource? Resolve(string? code, string? path, string? scriptName, RunnerConfig config, out string? rejection)
    {
        ArgumentNullException.ThrowIfNull(config);
        rejection = null;
        if (code is not null)
        {
            if (!config.AllowInlineCode)
            {
                rejection = "Inline code is turned off by config (allowInlineCode: false). Run a reviewed script by 'path' from one of the "
                    + "allowedScriptFolders instead.";
                return null;
            }

            return new ScriptSource(code, scriptName ?? "inline_script.py", null, Hash(code));
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            rejection = "No script: send 'code' or 'path'.";
            return null;
        }

        if (config.AllowedScriptFolders.Count == 0)
        {
            rejection = "Running scripts by 'path' is turned off: config allowedScriptFolders is empty. Ask the user to add the "
                + "script's folder to allowedScriptFolders in config.json, or send the script text in 'code'.";
            return null;
        }

        if (!System.IO.Path.IsPathFullyQualified(path))
        {
            rejection = "'path' must be a full path such as C:\\Scripts\\report.py, not '" + path + "'.";
            return null;
        }

        string full;
        try
        {
            full = RealPath(System.IO.Path.GetFullPath(path));
        }
        catch (IOException ex)
        {
            rejection = "'path' could not be resolved: " + ex.Message;
            return null;
        }
        catch (UnauthorizedAccessException ex)
        {
            rejection = "'path' could not be resolved: " + ex.Message;
            return null;
        }

        if (!full.EndsWith(".py", StringComparison.OrdinalIgnoreCase))
        {
            rejection = "Only .py files can be run; '" + full + "' is not one.";
            return null;
        }

        string? folder = config.AllowedScriptFolders
            .Select(f => RealPath(System.IO.Path.GetFullPath(f)).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar)
            .FirstOrDefault(f => full.StartsWith(f, StringComparison.OrdinalIgnoreCase));
        if (folder is null)
        {
            rejection = "'" + full + "' is outside the allowed script folders (config allowedScriptFolders: "
                + string.Join(", ", config.AllowedScriptFolders) + "). Use a script from one of those folders.";
            return null;
        }

        var file = new FileInfo(full);
        if (!file.Exists)
        {
            rejection = "Script file not found: '" + full + "'.";
            return null;
        }

        if (file.Length > MaxScriptBytes)
        {
            rejection = "Script file is larger than 2 MB: '" + full + "'.";
            return null;
        }

        string text = File.ReadAllText(full, Encoding.UTF8);
        return new ScriptSource(text, file.Name, full, Hash(text));
    }

    /// <summary>Computes the lowercase hex SHA-256 of text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The hash.</returns>
    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string RealPath(string path)
    {
        // Follow symbolic links and junctions on the path and its parents, so a link inside an
        // allowed folder cannot point outside it.
        string? current = path;
        var parts = new Stack<string>();
        while (current is not null)
        {
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.Exists && info.LinkTarget is not null)
            {
                FileSystemInfo? target = info.ResolveLinkTarget(returnFinalTarget: true);
                string resolved = target?.FullName ?? current;
                return parts.Aggregate(resolved, System.IO.Path.Combine);
            }

            parts.Push(System.IO.Path.GetFileName(current));
            current = System.IO.Path.GetDirectoryName(current);
        }

        return path;
    }
}
