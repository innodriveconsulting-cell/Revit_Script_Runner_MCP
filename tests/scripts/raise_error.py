# Changes the model, then fails: the change must be rolled back and the traceback must name line 9.
from Autodesk.Revit.DB import FilteredElementCollector, Level, Transaction

level = FilteredElementCollector(doc).OfClass(Level).FirstElement()
t = Transaction(doc, "Change before error")
t.Start()
level.Name = level.Name + "_ERRTEST"
t.Commit()
raise ValueError("deliberate test error on line 9")
