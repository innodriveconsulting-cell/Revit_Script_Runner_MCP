# Unbounded recursion: must end as RecursionError with a note, and Revit must stay alive.
def descend(n):
    return descend(n + 1)


descend(0)
