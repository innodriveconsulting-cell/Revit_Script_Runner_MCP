# Posts an Error-severity failure on purpose, so Revit rolls the transaction back.
from Autodesk.Revit.DB import FailureMessage, FailureSeverity, FilteredElementCollector, Level, Transaction

registry = app.GetFailureDefinitionRegistry()
definition = None
for candidate in registry.ListAllFailureDefinitions():
    if candidate.GetSeverity() == FailureSeverity.Error:
        definition = candidate
        break

level = FilteredElementCollector(doc).OfClass(Level).FirstElement()
t = Transaction(doc, "Post an error")
t.Start()
level.Name = level.Name + "_ERR"
message = FailureMessage(definition.GetId())
message.SetFailingElement(level.Id)
doc.PostFailure(message)
status = t.Commit()
OUT = {"commit": str(status), "failure": definition.GetDescriptionText()}
