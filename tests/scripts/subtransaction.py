# A Transaction containing one SubTransaction that is rolled back and one that is committed.
from Autodesk.Revit.DB import (BuiltInParameter, ElementId, SubTransaction, Transaction)

element = doc.GetElement(ElementId(int(IN[0])))
parameter = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)

t = Transaction(doc, "Sub-transactions")
t.Start()
discarded = SubTransaction(doc)
discarded.Start()
parameter.Set("DISCARDED")
discarded.RollBack()
kept = SubTransaction(doc)
kept.Start()
parameter.Set("KEPT")
kept.Commit()
t.Commit()
OUT = parameter.AsString()
