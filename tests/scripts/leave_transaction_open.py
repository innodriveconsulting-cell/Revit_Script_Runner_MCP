# Bug on purpose: starts a transaction and never ends it. The runner must roll it back.
from Autodesk.Revit.DB import FilteredElementCollector, Level, Transaction

level = FilteredElementCollector(doc).OfClass(Level).FirstElement()
t = Transaction(doc, "Never closed")
t.Start()
level.Name = level.Name + "_OPEN"
OUT = "transaction left open"
