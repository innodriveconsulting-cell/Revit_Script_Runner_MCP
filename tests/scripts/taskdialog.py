# Shows a dialog: must be refused before running (status rejected, line 3).
from Autodesk.Revit.UI import TaskDialog
TaskDialog.Show("Script Runner", "This must never appear")
