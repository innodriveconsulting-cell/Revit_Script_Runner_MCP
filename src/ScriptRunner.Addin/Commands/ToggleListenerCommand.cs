using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ScriptRunner.Addin.Commands;

/// <summary>Ribbon button: starts or stops the listener.</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class ToggleListenerCommand : IExternalCommand
{
    /// <inheritdoc/>
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        ArgumentNullException.ThrowIfNull(commandData);
        if (RunnerController.Current is null)
        {
            message = "Revit Script Runner did not start correctly; see its log folder.";
            return Result.Failed;
        }

        RunnerController.Current.Toggle(commandData.Application.ActiveUIDocument?.Document.Title);
        return Result.Succeeded;
    }
}
