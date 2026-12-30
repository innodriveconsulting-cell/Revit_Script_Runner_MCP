# two transactions; Revit rolls back the second (an Error failure posted on purpose).
# Expected in dry_run: status success, partial true, failedTransactions names "Test failing step",
# the pipe from the first transaction still listed as added. Use dry_run only.
from Autodesk.Revit.DB import FailureMessage, FailureSeverity, FilteredElementCollector, Level, Transaction, XYZ
from Autodesk.Revit.DB.Plumbing import Pipe, PipeType, PipingSystemType

level = sorted(FilteredElementCollector(doc).OfClass(Level), key=lambda lv: lv.Elevation)[0]
pipe_type = FilteredElementCollector(doc).OfClass(PipeType).FirstElement()
system_type = FilteredElementCollector(doc).OfClass(PipingSystemType).FirstElement()

t = Transaction(doc, "Test working step")
t.Start()
z = level.Elevation + 3.0
pipe = Pipe.Create(doc, system_type.Id, pipe_type.Id, level.Id, XYZ(-1000.0, -1010.0, z), XYZ(-990.0, -1010.0, z))
first = str(t.Commit())

definition = None
for candidate in app.GetFailureDefinitionRegistry().ListAllFailureDefinitions():
    if candidate.GetSeverity() == FailureSeverity.Error:
        definition = candidate
        break

t = Transaction(doc, "Test failing step")
t.Start()
level.Name = level.Name + "_ERR"
message = FailureMessage(definition.GetId())
message.SetFailingElement(level.Id)
doc.PostFailure(message)
second = str(t.Commit())
OUT = {"working step": first, "failing step": second, "pipe": pipe.Id}
