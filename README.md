# Revit Script Runner MCP

Let an AI agent run Python scripts inside a running Autodesk Revit, see exactly what each script
would change, and only then keep the result.

Revit Script Runner has two parts that work together on one Windows PC:

- a **Revit add-in** (C#) that runs scripts inside Revit, and
- a **local MCP server** (Python) that gives AI agents such as Claude Code or Claude Desktop the
  tools to use it.

```
AI agent  --stdio (MCP)-->  MCP server  --named pipe, this PC only-->  Revit add-in  -->  model
```

> **Version 0.0.1, first public release.** Revit 2027 on Windows only. Use it on **copies** of
> your models until you trust your scripts and settings.

## What it does

- **Dry run first.** A script runs for real, the agent gets a full report of what was added,
  modified and deleted, and then everything is rolled back.
- **Commit what was checked.** `commit_dry_run` repeats exactly the script, inputs and document of
  a successful dry run.
- **All or nothing.** If a script or Revit reports an error during a commit, every change of that
  run is rolled back. The model is never left half-changed.
- **Full feedback without a person at the screen.** The agent receives the script's `OUT` value,
  printed output, the error traceback with line numbers, Revit warnings with element ids, and any
  dialogs Revit tried to show.
- **Undo.** The runner's newest commits can be undone through Revit's own Undo.
- **Dynamo-style scripts work.** `DocumentManager`, `TransactionManager`, `IN`, `OUT` and
  `UnwrapElement` behave as in a Dynamo Python node. Dynamo itself is not needed.
- **Local only.** No network port and no outbound calls. The connection is limited to your
  Windows user and protected by a token.

It does not replace tools that read the model, such as Autodesk's own Revit MCP server. The two
can be used side by side.

## Quick start

You need Windows, Revit 2027 and Python 3.12 or later.

1. **Download** `RevitScriptRunner-0.0.1.zip` from the
   [releases page](https://github.com/innodriveconsulting-cell/Revit_Script_Runner_MCP/releases).
   Right-click it, choose *Properties*, tick *Unblock*, then extract it to a folder you will keep,
   for example `C:\Tools\RevitScriptRunner`.
2. **Close Revit and install the add-in** from that folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\tools\install.ps1
   ```

3. **Set up the MCP server**:

   ```powershell
   cd src\ScriptRunner.Mcp
   python -m venv .venv
   .venv\Scripts\python -m pip install --require-hashes -r requirements.txt
   .venv\Scripts\python -m pip install --no-deps -e .
   ```

4. **Start Revit 2027**, choose *Always Load* when asked about the add-in, and open a copy of a
   model. On the *Add-Ins* tab, the *Script Runner* panel should show the Listener as *Running*.
5. **Connect your agent.** For Claude Code (use your own folder):

   ```powershell
   claude mcp add revit-script-runner -- "C:\Tools\RevitScriptRunner\src\ScriptRunner.Mcp\.venv\Scripts\python.exe" -m script_runner_mcp
   ```

6. **Try it.** Ask the agent: *"Call get_guide, ping and list_revit_sessions, then dry-run a
   script that counts the walls in the active document."*

The full steps, other agents, building from source and fixes for common problems are in
[docs/INSTALL.md](docs/INSTALL.md).

## The tools an agent gets

| Tool | What it does |
|---|---|
| `get_guide` | Returns the full guide for agents: workflow, script rules, result fields |
| `ping` | Checks that Revit is reachable, idle or busy, and which settings apply |
| `list_revit_sessions` | Lists running Revits, their open documents, and unsaved and undoable commits |
| `run_script` | Runs a script as `dry_run` or `commit` |
| `commit_dry_run` | Commits exactly what a successful dry run checked |
| `undo_last_commit` | Undoes the runner's newest commits (1 to 10) |
| `list_runs`, `get_run` | Read earlier results from the run log, also when Revit is closed |

## Example

```python
from Autodesk.Revit.DB import FilteredElementCollector, Level, Line, Transaction, Wall, XYZ

level = FilteredElementCollector(doc).OfClass(Level).FirstElement()
t = Transaction(doc, "Create one wall")
t.Start()
wall = Wall.Create(doc, Line.CreateBound(XYZ(0, 0, 0), XYZ(20, 0, 0)), level.Id, False)
t.Commit()
OUT = wall.Id
```

As a `dry_run`, this reports one added wall and leaves the model unchanged. If that is what you
wanted, the agent calls `commit_dry_run` with the returned `runId`.

## Read this before using it on real models

- Scripts run with your full Windows rights. The runner controls and records what runs, but it is
  **not a sandbox**. Read [SECURITY.md](SECURITY.md).
- Model changes can be rolled back. **Files, exports and network calls made by a script cannot.**
- The runner never saves your model. Saving stays with you.
- Revit's window is frozen while a script runs.
- By default an agent may commit without a dry run. For project work, use the stricter preset in
  [docs/CONFIGURATION.md](docs/CONFIGURATION.md).

## Documentation

| Document | For |
|---|---|
| [docs/INSTALL.md](docs/INSTALL.md) | Installing, connecting agents, upgrading, troubleshooting, uninstalling |
| [docs/USAGE.md](docs/USAGE.md) | Workflow, writing scripts, tool inputs, the result object |
| [docs/CONFIGURATION.md](docs/CONFIGURATION.md) | All safety settings and ready-made presets |
| [SECURITY.md](SECURITY.md) | What is protected, what is not, reporting a problem |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | How it works inside and why |
| [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) | Building, testing, repository layout, making a release |
| [CHANGELOG.md](CHANGELOG.md) | Changes per version |

## Licence

[Apache License 2.0](LICENSE). Third-party components are listed in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

This is an independent project. It is not made, endorsed or supported by Autodesk. Autodesk, Revit
and Dynamo are trademarks of their owners.
