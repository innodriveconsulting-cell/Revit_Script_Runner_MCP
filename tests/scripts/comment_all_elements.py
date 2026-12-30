# modifies many elements so the change lists are cut (maxListedChanges, default 50).
# Sets "Comments" on every element of the categories below; use dry_run only.
from Autodesk.Revit.DB import BuiltInCategory, BuiltInParameter, FilteredElementCollector, Transaction

categories = [BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_Walls]
changed = 0
t = Transaction(doc, "Test comments")
t.Start()
try:
    for category in categories:
        for element in list(FilteredElementCollector(doc).OfCategory(category).WhereElementIsNotElementType()):
            parameter = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
            if parameter is not None and not parameter.IsReadOnly:
                parameter.Set("gate7")
                changed += 1
    t.Commit()
except Exception:
    t.RollBack()
    raise
OUT = changed
