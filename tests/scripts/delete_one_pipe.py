# deletes the pipe with id IN[0]. Run as dry_run, then commit_dry_run: both results should
# report the deleted element under the same category ("Pipes"), not "(no category)".
from Autodesk.Revit.DB import ElementId, Transaction

t = Transaction(doc, "Test delete one pipe")
t.Start()
deleted = doc.Delete(ElementId(int(IN[0])))
t.Commit()
OUT = [i.Value for i in deleted]
