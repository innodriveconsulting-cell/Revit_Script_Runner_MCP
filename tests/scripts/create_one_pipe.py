# Creates one 10 ft pipe on the lowest level using the first pipe type and piping system type.
from Autodesk.Revit.DB import FilteredElementCollector, Level, Transaction, XYZ
from Autodesk.Revit.DB.Plumbing import Pipe, PipeType, PipingSystemType

levels = sorted(FilteredElementCollector(doc).OfClass(Level), key=lambda lv: lv.Elevation)
pipe_type = FilteredElementCollector(doc).OfClass(PipeType).FirstElement()
system_type = FilteredElementCollector(doc).OfClass(PipingSystemType).FirstElement()
if not levels or pipe_type is None or system_type is None:
    raise RuntimeError("Model needs a level, a pipe type and a piping system type")

level = levels[0]
z = level.Elevation + 3.0
start = XYZ(-1000.0, -1000.0, z)
end = XYZ(-990.0, -1000.0, z)

t = Transaction(doc, "Create one test pipe")
t.Start()
try:
    pipe = Pipe.Create(doc, system_type.Id, pipe_type.Id, level.Id, start, end)
    t.Commit()
except Exception:
    t.RollBack()
    raise

OUT = {"pipe": pipe, "level": level.Name, "type": pipe_type.Name}
