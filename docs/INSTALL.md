# Installing and connecting

- [Requirements](#requirements)
- [Install from a release](#install-from-a-release)
- [Build from source](#build-from-source)
- [First start in Revit](#first-start-in-revit)
- [Connect an AI agent](#connect-an-ai-agent)
- [Check that it works](#check-that-it-works)
- [Upgrade](#upgrade)
- [Troubleshooting](#troubleshooting)
- [Uninstall](#uninstall)

## Requirements

| Item | Version | Needed for |
|---|---|---|
| Windows | 10 or 11, 64-bit | everything |
| Autodesk Revit | 2027 | running scripts |
| Python | 3.12 or later (tested on 3.14) | the MCP server |
| .NET SDK | 10.0.404 or a later 10.0 version | only to build from source |

The MCP server, your AI agent and Revit must run on the same PC under the same Windows user.
Administrator rights are not needed.

## Install from a release

1. Download `RevitScriptRunner-<version>.zip` from the
   [releases page](https://github.com/innodriveconsulting-cell/Revit_Script_Runner_MCP/releases).
2. Right-click the zip, choose *Properties*, tick *Unblock* and click *OK*. Windows marks
   downloaded files, and Revit may refuse to load an add-in that is still marked.
3. Extract it to a folder you will keep. The MCP server runs from this folder.
4. Close Revit. It locks the files of loaded add-ins.
5. In PowerShell, in the extracted folder, look at what will be copied and then install:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\tools\install.ps1 -WhatIf
   powershell -ExecutionPolicy Bypass -File .\tools\install.ps1
   ```

6. Set up the MCP server in its own Python environment:

   ```powershell
   cd src\ScriptRunner.Mcp
   python -m venv .venv
   .venv\Scripts\python -m pip install --require-hashes -r requirements.txt
   .venv\Scripts\python -m pip install --no-deps -e .
   ```

`install.ps1` only copies files. It puts the add-in in
`%APPDATA%\Autodesk\Revit\Addins\2027\ScriptRunner\` and the manifest `ScriptRunner.addin` next to
that folder.

## Build from source

```powershell
git clone https://github.com/innodriveconsulting-cell/Revit_Script_Runner_MCP.git
cd Revit_Script_Runner_MCP
dotnet build ScriptRunner.slnx -c Release
```

Then continue with steps 4 to 6 above. Revit does not have to be installed to build: the Revit API
reference files come from NuGet.

## First start in Revit

1. Start Revit 2027. The add-in is not code-signed, so Revit asks what to do. Choose *Always Load*.
2. Open the *Add-Ins* tab. The *Script Runner* panel has two buttons:
   - **Listener** shows *Running* or *Stopped*. Click it to switch. When stopped, no agent can
     reach this Revit.
   - **Open Logs** opens the log folder.

The listener starts with Revit.

## Connect an AI agent

The MCP server is a program the agent starts itself (stdio transport). Always use the Python
inside the `.venv` folder you created, with its full path.

**Claude Code**

```powershell
claude mcp add revit-script-runner -- "C:\Tools\RevitScriptRunner\src\ScriptRunner.Mcp\.venv\Scripts\python.exe" -m script_runner_mcp
```

**Claude Desktop**: edit `%APPDATA%\Claude\claude_desktop_config.json`, then restart the app:

```json
{
  "mcpServers": {
    "revit-script-runner": {
      "command": "C:\\Tools\\RevitScriptRunner\\src\\ScriptRunner.Mcp\\.venv\\Scripts\\python.exe",
      "args": ["-m", "script_runner_mcp"]
    }
  }
}
```

**Any other MCP client**: command `<folder>\src\ScriptRunner.Mcp\.venv\Scripts\python.exe`,
arguments `-m script_runner_mcp`, transport stdio.

## Check that it works

With Revit running and a model open, ask your agent to call `ping`. It should return the runner
version, `"revitVersion": "2027"` and `"state": "idle"`. Then ask for a dry run of:

```python
from Autodesk.Revit.DB import FilteredElementCollector, Wall
OUT = {"document": doc.Title, "walls": FilteredElementCollector(doc).OfClass(Wall).GetElementCount()}
```

## Upgrade

The add-in and the MCP server must come from the same release.

1. Close Revit.
2. Extract the new release over the old folder, or pull and rebuild.
3. Run `tools\install.ps1` again.
4. Repeat step 6 of the installation, in case dependencies changed.
5. **Restart your agent or reconnect the MCP server.** An agent keeps the server process it started
   earlier, so it would otherwise go on using the old version.

Your settings and run log are kept.

## Troubleshooting

| What you see | Cause and fix |
|---|---|
| `No running Revit with Script Runner` | Revit is not running, the add-in is not loaded, or the Listener is stopped. Check the *Script Runner* panel. |
| `... runs protocol X, but this MCP server speaks protocol Y` | The add-in and the running server differ in version. Reconnect the server in your agent first. If that does not help, repeat the [upgrade](#upgrade) steps. |
| `Unauthorized` | Revit or the listener was restarted during the call. Try again. |
| `Revit busy` | A command or dialog is open in Revit, or another script is running. Finish or close it. |
| `Several Revit sessions are running` | The agent must pass `session` with a pid from `list_revit_sessions`. |
| The agent does not start the server | The path to `python.exe` is wrong, or the folder was moved. A Python environment does not survive being moved: delete `.venv`, repeat step 6, and update the path in your agent. |
| No *Script Runner* panel in Revit | Check that `ScriptRunner.addin` is in `%APPDATA%\Autodesk\Revit\Addins\2027`, that the zip was unblocked, and that you did not choose *Do Not Load*. Reinstall if needed. |
| `Revit is running. Close Revit before installing` | Close every Revit window, then run the script again. |
| Every run is `rejected` with `config.json is invalid` | Fix or delete `%LOCALAPPDATA%\RevitScriptRunner\config.json`. See [CONFIGURATION.md](CONFIGURATION.md). |
| Undo is not confirmed within 30 seconds | A dialog or command is open in Revit, or someone is working in it. Check the model; use Undo in Revit if needed. |

Log files are in `%LOCALAPPDATA%\RevitScriptRunner\logs`.

## Uninstall

Close Revit, then run in the extracted folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\uninstall.ps1
```

This removes the add-in. Add `-RemoveData` to also delete your settings, run log and session files.
Then remove the server from your agent (`claude mcp remove revit-script-runner`) and delete the
folder.
