# Smoke test: globals, stdout and OUT. Changes nothing.
print("Hello from Script Runner")
OUT = {"title": doc.Title, "inputs": IN, "isFamily": doc.IsFamilyDocument}
