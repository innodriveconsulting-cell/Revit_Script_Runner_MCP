using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ScriptRunner.Addin.Commands;

/// <summary>Ribbon button: opens the log folder in Explorer.</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class OpenLogFolderCommand : IExternalCommand
{
    /// <inheritdoc/>
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        if (RunnerController.Current is null)
        {
            message = "Revit Script Runner did not start correctly.";
            return Result.Failed;
        }

        RunnerController.Current.OpenLogFolder();
        return Result.Succeeded;
    }
}
