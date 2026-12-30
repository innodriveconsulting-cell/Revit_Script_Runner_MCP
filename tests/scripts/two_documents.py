# Renames the first level in every open, editable project document.
from Autodesk.Revit.DB import FilteredElementCollector, Level, Transaction

changed = []
for document in app.Documents:
    if document.IsLinked or document.IsFamilyDocument or document.IsReadOnly:
        continue
    level = FilteredElementCollector(document).OfClass(Level).FirstElement()
    t = Transaction(document, "Two documents test")
    t.Start()
    level.Name = level.Name + "_TWO_DOCS"
    t.Commit()
    changed.append(document.Title)
OUT = {"changedDocuments": changed, "note": "needs two open project documents to be meaningful"}
