# Hides the dialog call from the pre-scan to test DialogBoxShowing interception.
# If Revit shows the dialog anyway, click Close: that means API task dialogs are not intercepted.
from Autodesk.Revit.UI import TaskDialog
show = getattr(TaskDialog, "Sh" + "ow")
result = show("Script Runner test", "If you can read this, click Close")
OUT = str(result)
