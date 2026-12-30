# duplicates a pipe type. Expected: changeSummaryByCategory.types has the new type, not
# instances; the listed added element has isType true. Use dry_run only.
from Autodesk.Revit.DB import FilteredElementCollector, Transaction
from Autodesk.Revit.DB.Plumbing import PipeType

source = FilteredElementCollector(doc).OfClass(PipeType).FirstElement()
t = Transaction(doc, "Test copy pipe type")
t.Start()
copy = source.Duplicate(source.Name + " gate8 copy")
t.Commit()
OUT = {"source": source.Name, "copy": copy.Name}
