# Records what Revit does when a script calls Save while the runner's transaction group is open.
try:
    doc.Save()
    OUT = "Save succeeded (unexpected)"
except Exception as error:
    OUT = "Save refused: {0}: {1}".format(type(error).__name__, error)
