using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ScriptRunner.Addin.Commands;

/// <summary>Keeps the ribbon buttons enabled even when no document is open.</summary>
public sealed class AlwaysAvailable : IExternalCommandAvailability
{
    /// <inheritdoc/>
    public bool IsCommandAvailable(UIApplication applicationData, CategorySet selectedCategories) => true;
}
