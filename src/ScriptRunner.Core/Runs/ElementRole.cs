namespace ScriptRunner.Core.Runs;

/// <summary>How a changed element is counted in the change summary.</summary>
public enum ElementRole
{
    /// <summary>Not known (for example an element deleted in a commit).</summary>
    Unknown,

    /// <summary>A placed element: a pipe, a wall, a view, a system.</summary>
    Instance,

    /// <summary>A type or definition: an ElementType, a family, a family type.</summary>
    Type,

    /// <summary>Revit-internal parts (center-line subelements, graphics styles): left out of lists and the summary.</summary>
    Ignored,
}
