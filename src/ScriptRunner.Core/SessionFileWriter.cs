using System.Security.AccessControl;
using System.Text.Json;
using ScriptRunner.Core.Security;

namespace ScriptRunner.Core;

/// <summary>Writes and deletes the session file with an ACL for the current user only.</summary>
public sealed class SessionFileWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly RunnerPaths _paths;

    /// <summary>Initializes a new instance of the <see cref="SessionFileWriter"/> class.</summary>
    /// <param name="paths">The runner paths.</param>
    public SessionFileWriter(RunnerPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _paths = paths;
    }

    /// <summary>Writes (or replaces) the session file atomically.</summary>
    /// <param name="session">The session contents.</param>
    /// <returns>The file path.</returns>
    public string Write(SessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var directory = new DirectoryInfo(_paths.SessionsDirectory);
        if (!directory.Exists)
        {
            directory.Create(UserOnlyAcl.ForDirectory());
        }

        string target = _paths.SessionFile(session.Pid);
        string temporary = target + ".tmp";
        byte[] content = JsonSerializer.SerializeToUtf8Bytes(session, JsonOptions);

        var tempInfo = new FileInfo(temporary);
        using (FileStream stream = tempInfo.Create(
            FileMode.Create, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, UserOnlyAcl.ForFile()))
        {
            stream.Write(content);
        }

        // A move on the same volume is atomic and keeps the file's ACL, so readers never see half a file.
        File.Move(temporary, target, overwrite: true);
        return target;
    }

    /// <summary>Deletes the session file for a process, if present.</summary>
    /// <param name="processId">The Revit process id.</param>
    public void Delete(int processId)
    {
        string target = _paths.SessionFile(processId);
        if (File.Exists(target))
        {
            File.Delete(target);
        }
    }
}
