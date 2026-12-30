# Creates two identical pipes in the same place; Revit may warn about the overlap.
from Autodesk.Revit.DB import FilteredElementCollector, Level, Transaction, XYZ
from Autodesk.Revit.DB.Plumbing import Pipe, PipeType, PipingSystemType

level = sorted(FilteredElementCollector(doc).OfClass(Level), key=lambda lv: lv.Elevation)[0]
pipe_type = FilteredElementCollector(doc).OfClass(PipeType).FirstElement()
system_type = FilteredElementCollector(doc).OfClass(PipingSystemType).FirstElement()
z = level.Elevation + 3.0
start = XYZ(-1000.0, -1010.0, z)
end = XYZ(-990.0, -1010.0, z)

t = Transaction(doc, "Two overlapping pipes")
t.Start()
first = Pipe.Create(doc, system_type.Id, pipe_type.Id, level.Id, start, end)
second = Pipe.Create(doc, system_type.Id, pipe_type.Id, level.Id, start, end)
status = t.Commit()
OUT = {"pipes": [first, second], "commit": str(status)}
