# the pre-scan must warn about deleting inside a live collector loop (line 9).
# The delete never runs (the condition is always false), so the run changes nothing.
from Autodesk.Revit.DB import FilteredElementCollector, Transaction, Wall

t = Transaction(doc, "Test scan")
t.Start()
for wall in FilteredElementCollector(doc).OfClass(Wall):
    if wall.Id.Value < 0:
        doc.Delete(wall.Id)
t.Commit()
OUT = "no element deleted"
