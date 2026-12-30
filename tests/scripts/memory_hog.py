# Keeps allocating: must stop at max_memory_mb (send 256) without crashing Revit.
data = []
while True:
    data.append("x" * 100000)
