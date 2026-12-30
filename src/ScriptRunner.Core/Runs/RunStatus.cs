namespace ScriptRunner.Core.Runs;

/// <summary>Values of <see cref="RunResult.Status"/>.</summary>
public static class RunStatus
{
    /// <summary>The script ran to the end and Revit reported no errors.</summary>
    public const string Success = "success";

    /// <summary>The script raised a Python or .NET exception.</summary>
    public const string ScriptError = "script_error";

    /// <summary>Revit reported an error (failure of severity Error, or an unknown dialog in commit).</summary>
    public const string RevitError = "revit_error";

    /// <summary>The script exceeded its time limit.</summary>
    public const string Timeout = "timeout";

    /// <summary>The run was refused before it started; see notes.</summary>
    public const string Rejected = "rejected";
}
