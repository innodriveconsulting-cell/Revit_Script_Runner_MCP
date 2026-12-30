# a warning raised inside a family document the script opens. Expected: the warning's
# documentTitle is the family document, not the target; pre-scan note for fdoc.Close only.
# Use dry_run only. IN[0] = family name (default: first editable family).
from Autodesk.Revit.DB import FailureMessage, FailureSeverity, Family, FilteredElementCollector, Transaction

wanted = IN[0] if IN else None
family = None
for candidate in FilteredElementCollector(doc).OfClass(Family):
    if candidate.IsEditable and not candidate.IsInPlace and (wanted is None or candidate.Name == wanted):
        family = candidate
        break

definition = None
for candidate in app.GetFailureDefinitionRegistry().ListAllFailureDefinitions():
    if candidate.GetSeverity() == FailureSeverity.Warning:
        definition = candidate
        break

fdoc = doc.EditFamily(family)
try:
    t = Transaction(fdoc, "Test family warning")
    t.Start()
    fdoc.PostFailure(FailureMessage(definition.GetId()))
    status = str(t.Commit())
finally:
    fdoc.Close(False)
OUT = {"family": family.Name, "familyDocument": fdoc.Title if fdoc.IsValidObject else family.Name + ".rfa", "commit": status}
