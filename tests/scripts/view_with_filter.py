# Creates a 3D view and a view filter on Walls (Comments contains a marker) and applies it.
from System.Collections.Generic import List
from Autodesk.Revit.DB import (BuiltInCategory, BuiltInParameter, ElementId, ElementParameterFilter,
                               FilteredElementCollector, ParameterFilterElement,
                               ParameterFilterRuleFactory, Transaction, View3D, ViewFamily,
                               ViewFamilyType)

view_type = [v for v in FilteredElementCollector(doc).OfClass(ViewFamilyType)
             if v.ViewFamily == ViewFamily.ThreeDimensional][0]
categories = List[ElementId]()
categories.Add(ElementId(BuiltInCategory.OST_Walls))
rule = ParameterFilterRuleFactory.CreateContainsRule(
    ElementId(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS), "SCRIPT_RUNNER_TEST")

t = Transaction(doc, "View with filter")
t.Start()
view = View3D.CreateIsometric(doc, view_type.Id)
view.Name = "Script Runner test view"
view_filter = ParameterFilterElement.Create(doc, "Script Runner test filter", categories,
                                            ElementParameterFilter(rule))
view.AddFilter(view_filter.Id)
t.Commit()
OUT = {"view": view, "filter": view_filter}
