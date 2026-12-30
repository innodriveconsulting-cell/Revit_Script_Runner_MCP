# Architecture

This document explains how Revit Script Runner works and why it is built this way. It is written for
readers who know Revit and some Python, but not necessarily C# or the Revit API.

- [Key terms](#key-terms)
- [Components](#components)
- [Threads](#threads)
- [What happens during a run](#what-happens-during-a-run)
- [Keeping or undoing changes](#keeping-or-undoing-changes)
- [Python engine](#python-engine)
- [Transport and authentication](#transport-and-authentication)
- [Files](#files)
- [What can go wrong](#what-can-go-wrong)
- [Versioning](#versioning)
- [Acknowledgements](#acknowledgements)

## Key terms

| Term | Meaning |
|---|---|
| Add-in | A .NET library that Revit loads at start-up because a small `.addin` file points to it. |
| Main thread | The one thread on which Revit allows its API to be used. |
| ExternalEvent | Revit's official way to ask: "when you are idle, call my code on the main thread". |
| Transaction | Revit's unit of change. All model changes happen inside one. |
| TransactionGroup | A wrapper around several transactions. It can undo all of them, even committed ones, or merge them into one Undo entry. |
| Failure | A warning or error that Revit raises when a transaction commits. |
| Named pipe | A Windows channel between two programs on the same PC. |
| MCP server | A small program the AI agent starts. It offers tools to the agent. |

## Components

```
AI agent
   |  stdio (Model Context Protocol)
   v
MCP server, Python                      src/ScriptRunner.Mcp
   |  named pipe, JSON-RPC 2.0, token on every request
   v
Add-in, C#, inside Revit.exe
   PipeListener, RequestRouter          background threads, no Revit API
   MainThreadDispatcher                 queue, wakes Revit through ExternalEvent
   RevitRunHandler                      Revit's main thread
   IronPythonEngine                     runs the script
   v
Revit API and the open model
```

| Project | Content |
|---|---|
| `src/ScriptRunner.Core` | Everything that does not need Revit: transport, protocol, token, queue, settings, limits, script check, change report, run log. Can be tested without Revit. |
| `src/ScriptRunner.Python` | The IronPython engine, time and memory guard, and the stand-in for Dynamo's `RevitServices`. |
| `src/ScriptRunner.Addin` | The thin layer that uses the Revit API: start-up, ribbon, run handler, failure and dialog capture, undo. |
| `src/ScriptRunner.Mcp` | The MCP server: finds running Revits, sends requests, reads the run log, describes the tools to agents. |
| `tools/ScriptRunner.DevHost` | A stand-in for Revit with the real listener and engine, for tests. |

The runner does not sit between a script and the Revit API. A script calls the API directly. The
runner prepares the run, watches through Revit's events, and decides afterwards whether the changes
are kept.

## Threads

The Revit API may only be used on Revit's main thread, and only when Revit hands over control.
Waiting for a message on that thread would freeze Revit. So:

1. A background thread waits on the pipe. It checks the request and the token, and never touches
   the Revit API.
2. A valid request goes into a queue, and `ExternalEvent.Raise()` tells Revit there is work.
3. When Revit is idle it calls the add-in on the main thread, which handles one job.
4. The result goes back to the waiting background thread and to the agent.

Because of this, `ping` can answer "busy" while a script runs, and runs never overlap. Listening to
Revit's `Idling` event instead was rejected: it fires rarely when nobody uses Revit, which is exactly
the situation here.

## What happens during a run

1. **Check the request.** Size, token, inputs, settings, and a text check of the script for mistakes
   such as dialogs, `input()`, or a `while True` without a `break`.
2. **Wait for Revit.** If it stays busy longer than `queueWaitSeconds`, the run is `rejected`.
3. **Find the document.** The active one, or the one with the given title. Rules for blocked documents
   and required dry runs are applied here.
4. **Open a transaction group** on every open document that can be edited. A script that also changes
   a second document can then be undone too.
5. **Listen** for changes, failures and dialogs.
6. **Run the script** with the time and memory guard on.
7. **Close what is still open.** A Dynamo-style transaction is committed inside the group. A plain
   `Transaction` left open is rolled back and counts as a script error.
8. **Decide the status,** and describe the changed elements while they still exist.
9. **Keep or undo.** A successful commit merges the group into one Undo entry. Anything else is rolled
   back.
10. **Clean up.** Event handlers are removed, documents the script left open are closed without saving
    where possible, and the run log is written.

### Failures

Scripts open their own transactions, so failures are caught mainly through Revit's application-wide
`FailuresProcessing` event. Warnings are recorded and deleted so that no dialog appears. An error
rolls back its transaction. In a commit, one error means nothing is kept. In a dry run, the rest of
the script's result is still reported as `partial`, because that is useful for fixing the script.

### Dialogs

A dialog in an unattended run means Revit wants a decision that a person normally makes. It is
answered with Cancel or Close, the least harmful choice. In a commit, the result is then not kept,
unless the settings contain a known-safe answer for that dialog.

### Change report

Changes are collected through `DocumentChanged` and reduced to their net effect: an element that is
added and later deleted is not reported. Placed elements and types are counted separately.
Revit-internal parts, such as the centre lines of pipes, are left out.

Deleted elements no longer exist after a commit, so their names and categories are taken from the dry
run that `commit_dry_run` repeats.

## Keeping or undoing changes

### Why a transaction group

Wrapping the whole script in a single transaction would be simpler, but does not work well:

- Revit allows one open transaction per document, so scripts that open their own would fail.
- Some operations, such as `EditFamily`, are not allowed while a transaction is open.
- Later steps often need the committed result of earlier ones.

With a group, a script can use as many transactions as it needs, and all of them can still be undone
together.

### `commit_dry_run`

The request of every successful dry run is kept in Revit's memory for 30 minutes. A commit then
repeats exactly that request. The agent does not send the script twice, and there is no file that
could be changed in between. A script that came from a file is read again, and refused if it changed.

### Undo

The Revit API has no undo method. The runner posts Revit's own Undo command, and only when its commit
is still the last change in the active document. It reports success once Revit confirms, by name,
that this commit was undone. After posting the command the runner stays quiet for a few seconds,
because sending Revit more work at that moment can keep the command from running.

## Python engine

Scripts run on **IronPython 3.4**, a Python implementation in .NET.

| Reason | Detail |
|---|---|
| Safe next to Dynamo | A process can hold only one standard Python (CPython). Dynamo 2027 already loads its own, and a second one could clash. |
| Direct access to the Revit API | No bridge is needed. Python classes can implement Revit interfaces. |
| Can be stopped | A trace hook can end a script that runs too long. |
| Simple to install | A few DLLs next to the add-in, and no Python installation in Revit. |

The price is the older language level and no compiled packages such as numpy. The engine sits behind
the interface `IScriptEngine`, so another one can be added.

**Isolation.** One engine is used per Revit session, with a fresh scope per run. Variables do not
carry over to the next run.

**Call depth.** Revit's main thread has a small stack, and a stack overflow would crash Revit. The
depth is therefore limited to 50. The standard library is loaded once at start-up on a separate thread
with a large stack.

**Dynamo compatibility.** Python modules named `RevitServices.Persistence` and
`RevitServices.Transactions` stand in for Dynamo's library. They pass calls to the runner, so those
transactions also run inside the group. `clr.AddReference` ignores Dynamo's libraries and otherwise
prefers what Revit has already loaded.

## Transport and authentication

- **Pipe:** `\\.\pipe\RevitScriptRunner-<process id>`. Access is limited to the current Windows user.
- **Messages:** one JSON-RPC 2.0 object per line, UTF-8, at most 2 MB per request.
- **Token:** 32 random bytes, new for each listener start, and compared in constant time. A wrong or
  missing token gives error `-32001`.
- **Session file:** `sessions\<process id>.json` holds the pipe name and token. Only the current user
  can read it, and it is deleted when Revit closes. The MCP server ignores files of processes that no
  longer run.
- **Methods:** `ping`, `list_documents`, `run_script`, `commit_dry_run`, `undo_last_commit`. The tools
  `get_run` and `list_runs` read the run log directly and work without Revit.

## Files

Everything is in `%LOCALAPPDATA%\RevitScriptRunner\`. This folder is private to the user, needs no
administrator rights, and is not copied to other PCs by roaming profiles.

| Path | Content |
|---|---|
| `config.json` | [Settings](CONFIGURATION.md) |
| `sessions\` | Pipe name and token of each running Revit |
| `runs\` | One folder per run, see [USAGE.md](USAGE.md#the-run-log) |
| `logs\` | Add-in log |

## What can go wrong

| Situation | What the runner does |
|---|---|
| Endless loop | Stops the script at the time limit and rolls back. A loop around a bare `except:` may not be stoppable; the script check warns about it. |
| One very long Revit operation | Cannot interrupt it. The time limit takes effect afterwards. |
| Deep recursion | Raises a normal Python error at depth 50. |
| Memory use grows too much | Stops the script. |
| Script changes far too much | The dry run shows it, and `maxChangedElements` refuses the commit. |
| Script tries to show a window | Refuses it before running when the script check recognises it. |
| Revit is in use | Waits, then answers "Revit busy". |
| Two agents at once | Handles one run after the other. |
| Agent stops waiting | The run continues, and its result is in the run log. |
| Revit crashes | The saved file is untouched, because the runner never saves. Unsaved work is lost. |

## Versioning

The add-in and the MCP server share one version number, and a test checks that they match. A separate
protocol number describes the message format (currently 3). The server refuses to talk to an add-in
with another protocol number.

## Acknowledgements

Some design ideas came from studying the open-source `mcp-servers-for-revit` family of projects
(MIT licence), including the local JSON-RPC listener and the waitable `ExternalEvent` handler. No code
was copied from them.
