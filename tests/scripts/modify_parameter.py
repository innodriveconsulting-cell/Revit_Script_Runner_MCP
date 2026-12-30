# Sets the Comments parameter of element IN[0] (an element id) to a marker text.
from Autodesk.Revit.DB import BuiltInParameter, ElementId, Transaction

element = doc.GetElement(ElementId(int(IN[0])))
if element is None:
    raise ValueError("No element with id {0}".format(IN[0]))
parameter = element.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
if parameter is None or parameter.IsReadOnly:
    raise ValueError("Element {0} has no writable Comments parameter".format(IN[0]))

t = Transaction(doc, "Set comments")
t.Start()
parameter.Set("SCRIPT_RUNNER_TEST")
t.Commit()
OUT = {"element": element, "comments": parameter.AsString()}
