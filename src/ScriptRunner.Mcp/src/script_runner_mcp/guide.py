"""Longer guidance for agents, served as the script_runner_guide prompt and resource."""

GUIDE = """# Revit Script Runner guide

Run Python (IronPython 3.4) inside a running Revit. Scripts use the Revit API directly.

## Loop
1. Read the model first if needed (Autodesk's Revit MCP tools, or a read-only script).
2. Scripts that create, modify or delete elements: run with mode "dry_run" first. Nothing is
   kept; you get exactly what would change.
3. Read `status`. On `script_error`, read `traceback` (it names the script line), fix, rerun.
4. Check `changeSummaryByCategory` and `changes` match your intent (right categories, right
   counts, no unexpected deletions), plus `warnings` and `notes`.
   `changes.counts` has the totals. `changes.added`, `.modified` and `.deleted` list at most 50
   elements each (config `maxListedChanges`) as {id, name, category, class, typeName,
   familyName, isType}; `isType` true means a type or family definition, not a placed element.
   When `changes.truncated` is true, `get_run(run_id, full=true)` returns every id.
   `changeSummaryByCategory` has `instances` (placed elements), `types` (element types,
   families, family types) and `ignored` (Revit-internal parts such as pipe center lines, left
   out of lists and counts).
5. Call `commit_dry_run` with the dry run's `runId`: it commits exactly the script, inputs and
   document that were checked, without sending the script again (kept 30 min, until committed,
   not across a Revit restart). If anything fails, everything is rolled back. A changed script
   needs a new dry run.
6. Read-only scripts (reports, checks) can go straight to "commit" or "dry_run"; both change
   nothing.

## Status values
- success: the script ended normally. In dry_run nothing was kept; in commit it was kept
  (`committed` is true).
- script_error: Python or Revit API exception. Read `traceback`; the model is unchanged.
- success with `partial: true` (dry_run only): the script finished, but Revit rolled back some of
  its transactions because of errors; `failedTransactions` lists them with Revit's messages and
  the rest of the changes are shown. Fix those before committing: a commit with the same errors is
  rolled back completely, and `commit_dry_run` refuses a partial dry run.
- revit_error: Revit reported an error (a `warnings` entry with severity Error), a dialog
  appeared during a commit, or the changes could not be kept. Read `warnings`, `dialogs`,
  `notes`. The model is unchanged.
- timeout: the script ran longer than `timeout_s` and was stopped. Split the work or raise
  `timeout_s`. The model is unchanged.
- rejected: refused by a rule; nothing was kept. Read `notes`: Revit busy, unknown document, a
  refused pattern (TaskDialog.Show, input()), or this computer's config.json policy (inline code
  off, path outside allowedScriptFolders, document blocked for commit, commit without a recent
  matching dry run, more changed elements than maxChangedElements). A `timeout_s` or
  `max_memory_mb` above the config limit is lowered to it, with a note, not refused.

## Undo and saving
`undo_last_commit` undoes the runner's newest commits through Revit's Undo (`count`, default 1,
up to 10), one at a time, only while each is still the document's last change and that document
is active. Any change by the user or another tool (for example Autodesk's Revit MCP) ends the
undo window for every earlier runner commit. `list_revit_sessions` shows per document
`runnerUndo` {undoableCommits, lastRunId, blockedReason}, plus `isModified`, `lastSavedUtc` and
`unsavedRunnerCommits`; `ping` shows the total unsaved runner commits. Saving is the user's job:
remind them when commits pile up unsaved.

## Scripts from files
`path` runs a .py file instead of `code`, only from folders listed in the runner's config.json
(`allowedScriptFolders`). The script's SHA-256 and resolved path are kept in the run log.

## Warnings, errors and dialogs
- Revit warnings (for example overlapping elements) are recorded in `warnings` with the element
  ids, `documentTitle` and `transaction`, and dismissed, so the run continues. They do not fail
  the run: check them before committing. A `documentTitle` other than the target means the
  warning came from another document the script opened (for example a family with EditFamily).
- Revit errors roll back the transaction that caused them; the run becomes revit_error.
- Dialogs are answered with Cancel (or Close) and recorded in `dialogs`. In dry_run the run
  continues; in commit it fails, because a result that depended on an automatic answer should
  be reviewed first. Revit's warning dialog has no text of its own: `relatedWarning` gives the
  failure recorded just before it.

## Limits
- `timeout_s` (default 300): Python code is stopped at the limit. A single long Revit API call
  (a big regenerate or export) cannot be interrupted and finishes first. Catch `Exception`, never
  use a bare `except:` or `except BaseException:`: those also catch the runner's stop, and an
  endless loop around one may then not be stoppable and would freeze Revit.
- `max_memory_mb` (default 2048): the script is stopped if Revit's managed memory grows more.
- Before running, the script text is scanned: dialogs, windows, picking and input() are
  refused; save/sync/close of the target, event subscriptions, `while True` without `break`
  and deleting inside a live collector loop get warnings in `notes`; saving or closing another
  document (a family copy) gets a note. Each note gives the line number and quotes the line.

## Script contract
- Globals: `doc` (target document), `uidoc`, `uiapp`, `app`, `IN` (list from `inputs`),
  `OUT = None`, `UnwrapElement(x)` (returns x), `__revit__` (= uiapp).
- `uidoc` is a UIDocument of the target. When the target is not the document active in Revit's
  window (result `activeDocument` differs from `document.title`, with a note), the visible view
  and the user's selection belong to the active document, not to `uidoc`.
- Set `OUT` to what you want back: str, number, bool, list, dict. Revit `Element` becomes
  {id, category, name}, `ElementId` an int, `XYZ` [x, y, z]; other objects their str().
  OUT is capped at 200 KB: return summaries, not raw dumps.
- `print()` goes to `stdout` (1 MB cap).
- Revit API namespaces import directly: `from Autodesk.Revit.DB import *`.
- Open and close your own transactions: `t = Transaction(doc, "name"); t.Start(); ...;
  t.Commit()`. Use try/finally so every transaction is committed or rolled back.
- Never show UI or call input(); nobody is at the screen.
- Python call depth is limited to 50 levels (Revit's main thread has a small stack): use loops,
  not recursion.
- Language level: Python 3.4 plus f-strings. No numpy/pandas or other C-extension libraries.
  Preloaded standard modules: os, sys, math, tempfile, json, re, collections, datetime,
  itertools, functools, random, string, shutil, glob, io, time, traceback, copy, csv, uuid,
  fnmatch, textwrap.

## What is not undone
Files written, exports, network calls, selection and active-view changes, and anything done to
documents that are not open in Revit. Saving or synchronising the model inside a script is not
supported.

## Dynamo scripts
Python-node scripts from Dynamo run unchanged when they use the Revit API:
- `clr.AddReference("RevitAPI")`, `("RevitAPIUI")`, `("RevitServices")` work.
- `DocumentManager.Instance.CurrentDBDocument`, `.CurrentUIDocument`, `.CurrentUIApplication`.
- `TransactionManager.Instance.EnsureInTransaction(doc)` opens one transaction (inside the run's
  group, with warnings captured); `TransactionTaskDone()` keeps it open, as in Dynamo;
  `ForceCloseTransaction()` commits it. Still open at the end: committed (noted in `notes`).
- `IN`, `OUT`, `UnwrapElement` behave as in a Python node.
- Deleting elements while looping over a live `FilteredElementCollector` fails under IronPython
  ("The iterator cannot proceed due to changes made to the Element table"). Loop over a copy:
  `for e in list(FilteredElementCollector(doc)...):`. The pre-scan warns about this pattern.
- Not available: Dynamo's geometry and wrapper libraries (`Revit.Elements`, `ToDSType`,
  `ToProtoType`, `Autodesk.DesignScript`, DSCore). Scripts using them fail with a note.
"""
