# Creates two identical walls in the same place: Revit warns that the walls overlap.
from Autodesk.Revit.DB import FilteredElementCollector, Level, Line, Transaction, Wall, XYZ

level = sorted(FilteredElementCollector(doc).OfClass(Level), key=lambda lv: lv.Elevation)[0]
line = Line.CreateBound(XYZ(-1000.0, -1020.0, level.Elevation), XYZ(-990.0, -1020.0, level.Elevation))

t = Transaction(doc, "Two overlapping walls")
t.Start()
first = Wall.Create(doc, line, level.Id, False)
second = Wall.Create(doc, line, level.Id, False)
status = t.Commit()
OUT = {"walls": [first, second], "commit": str(status)}
