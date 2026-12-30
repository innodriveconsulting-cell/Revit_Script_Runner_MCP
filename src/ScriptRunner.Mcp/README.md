# Revit Script Runner MCP server

Stdio MCP server that talks to the Revit Script Runner add-in over a user-only named pipe.
See `docs/INSTALL.md` and `docs/USAGE.md` in the repository.

```powershell
python -m venv .venv
.venv\Scripts\pip install --require-hashes -r requirements.txt
.venv\Scripts\pip install --no-deps -e .
.venv\Scripts\python -m script_runner_mcp
```
