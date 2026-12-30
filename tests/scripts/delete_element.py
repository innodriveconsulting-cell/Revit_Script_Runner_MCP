# Deletes element IN[0] and reports every id Revit deleted with it.
from Autodesk.Revit.DB import ElementId, Transaction

element_id = ElementId(int(IN[0]))
if doc.GetElement(element_id) is None:
    raise ValueError("No element with id {0}".format(IN[0]))

t = Transaction(doc, "Delete one element")
t.Start()
deleted = doc.Delete(element_id)
t.Commit()
OUT = {"requested": IN[0], "deletedIds": [i for i in deleted]}
