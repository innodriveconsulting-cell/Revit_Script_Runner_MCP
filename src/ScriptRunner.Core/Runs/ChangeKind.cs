namespace ScriptRunner.Core.Runs;

/// <summary>How an element changed.</summary>
public enum ChangeKind
{
    /// <summary>The element was created.</summary>
    Added,

    /// <summary>The element was modified.</summary>
    Modified,

    /// <summary>The element was deleted.</summary>
    Deleted,
}
