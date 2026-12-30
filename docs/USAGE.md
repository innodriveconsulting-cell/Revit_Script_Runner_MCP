# Using Revit Script Runner

- [The workflow](#the-workflow)
- [Writing scripts](#writing-scripts)
- [Dynamo scripts](#dynamo-scripts)
- [Tool reference](#tool-reference)
- [The result](#the-result)
- [Limits](#limits)
- [Undo and saving](#undo-and-saving)
- [The run log](#the-run-log)

Agents get most of this from the `get_guide` tool.

## The workflow

1. **Look.** Call `ping` and `list_revit_sessions` to see which Revit and documents are available.
2. **Dry run.** Call `run_script` with `mode: "dry_run"`. The script really runs, then everything
   is rolled back.
3. **Check.** Is `status` `success`? Do the counts, categories and warnings match what you wanted?
   If not, fix the script and dry-run again.
4. **Commit.** Call `commit_dry_run` with the dry run's `runId`. The script does not have to be
   sent again.
5. **Save.** A person reviews the model and saves it in Revit. The runner never saves.

Revit keeps a successful dry run for 30 minutes, until it is committed or Revit closes. At most 20
are kept.

## Writing scripts

Scripts are Python and call the Revit API directly.

### What a script can use

| Name | Meaning |
|---|---|
| `doc` | The target document |
| `uidoc` | A `UIDocument` of the target document |
| `uiapp`, `__revit__` | The `UIApplication` |
| `app` | The `Application` |
| `IN` | The list sent as `inputs` |
| `OUT` | Set this to the value you want back |
| `UnwrapElement(x)` | Returns `x`; there for Dynamo scripts |

### Rules

- Open and finish your own transactions. Several per script are fine.
- Do not show dialogs, ask the user to pick something, or call `input()`. Nobody is at the screen.
  Such scripts are refused before they run.
- Return summaries in `OUT`, not raw dumps. Text, numbers, booleans, lists and dictionaries come
  back as they are. An `Element` becomes `{id, category, name}`, an `ElementId` a number and an
  `XYZ` `[x, y, z]`.
- Catch `Exception`, never a bare `except:`. A bare `except:` also catches the runner's own stop
  signal.
- To delete elements in a loop, loop over a copy: `for e in list(FilteredElementCollector(doc)...)`.
- The language is IronPython 3.4 plus f-strings. The standard library is available. numpy, pandas
  and other compiled packages are not.
- Function calls can be nested at most 50 deep. Use loops instead of recursion.

### Pattern for a script that changes the model

```python
from Autodesk.Revit.DB import BuiltInParameter, FilteredElementCollector, Transaction, Wall

comment = IN[0]
changed = 0
t = Transaction(doc, "Set wall comments")
t.Start()
try:
    for wall in list(FilteredElementCollector(doc).OfClass(Wall)):
        parameter = wall.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
        if parameter is not None and not parameter.IsReadOnly:
            parameter.Set(comment)
            changed += 1
    t.Commit()
except Exception:
    t.RollBack()
    raise
OUT = {"walls changed": changed}
```

More examples are in [tests/scripts](../tests/scripts).

## Dynamo scripts

Code from a Dynamo Python node runs unchanged if it only uses the Revit API:

- `clr.AddReference("RevitAPI")`, `"RevitAPIUI"` and `"RevitServices"` work.
- `DocumentManager.Instance.CurrentDBDocument`, `.CurrentUIDocument` and `.CurrentUIApplication`
  point to the target document.
- `TransactionManager.Instance.EnsureInTransaction(doc)` opens a transaction,
  `TransactionTaskDone()` leaves it open as Dynamo does, and `ForceCloseTransaction()` commits it.
  One that is still open at the end is committed for you, with a note.

Dynamo's own geometry and wrapper libraries (`Revit.Elements`, `Autodesk.DesignScript`,
`ToDSType`, `DSCore`) are not available. Whole `.dyn` graphs cannot be run.

## Tool reference

`session` is the process id of the Revit to use, from `list_revit_sessions`. It is only needed when
more than one Revit is running.

### `run_script`

| Input | Default | Meaning |
|---|---|---|
| `mode` | required | `dry_run` or `commit` |
| `code` | | The script text. Send either `code` or `path`. |
| `path` | | Full path of a `.py` file in an [allowed folder](CONFIGURATION.md) |
| `inputs` | `[]` | Values for `IN` |
| `document` | active document | Exact title of an open document |
| `script_name` | | Name shown in tracebacks and the run log |
| `timeout_s` | `300` | Time limit in seconds |
| `max_memory_mb` | `2048` | Largest growth of Revit's managed memory |
| `session` | | See above |

### Other tools

| Tool | Inputs | Returns |
|---|---|---|
| `commit_dry_run` | `run_id`, `session` | The same result as `run_script`, with `fromDryRun` |
| `undo_last_commit` | `count` (1 to 10, default 1), `session` | `undone`, `undoneCount`, `undoneRunIds`, `runId`, `message` |
| `get_run` | `run_id`, `full` | The stored result and script. `full: true` adds every changed id. |
| `list_runs` | `limit` (default 20) | Recent runs, newest first |
| `list_revit_sessions` | `wait_seconds` | Sessions with their documents, `isModified`, `lastSavedUtc`, `unsavedRunnerCommits` and `runnerUndo` |
| `ping` | `session` | Versions, `state`, `pendingJobs`, active settings and unsaved runner commits |
| `get_guide` | | The guide for agents |

## The result

### Status

| `status` | Meaning | Next step |
|---|---|---|
| `success` | The script finished. A dry run was rolled back; a commit was kept (`committed: true`). | Check the changes, then commit |
| `success` with `partial: true` | Dry run only. Revit rolled back some of the script's transactions, listed in `failedTransactions`. It cannot be committed. | Fix those steps and dry-run again |
| `script_error` | Python or the Revit API raised an error. Nothing was kept. | Fix the line named in `traceback` |
| `revit_error` | Revit reported an error, or showed an unexpected dialog, during a commit. Nothing was kept. | Read `warnings`, `dialogs` and `notes` |
| `timeout` | The time limit was reached. Nothing was kept. | Split the work or raise `timeout_s` |
| `rejected` | A rule refused the run. Nothing was kept. | Read `notes` for the reason |

### Fields

| Field | Content |
|---|---|
| `runId`, `mode`, `status`, `committed`, `durationMs` | About the run |
| `runnerVersion`, `engine` | What ran it |
| `out`, `stdout`, `stderr`, `traceback` | What the script returned, printed or raised |
| `warnings` | `severity`, `message`, `elementIds`, `documentTitle`, `transaction` |
| `dialogs` | `id`, `message`, the automatic answer, and `relatedWarning` when the dialog had no text |
| `changes` | `counts`, then `added`, `modified` and `deleted` lists, and `truncated` |
| `changeSummaryByCategory` | Counts per category for `instances` (placed elements) and `types`; `ignored` counts Revit-internal parts |
| `partial`, `failedTransactions` | See the status table |
| `document`, `activeDocument` | The target, and the document active in Revit's window |
| `fromDryRun` | The dry run a commit repeated |
| `notes` | Automatic actions, lowered limits, script check findings, reasons for a refusal |

Each entry in a change list has `id`, `name`, `category`, `class`, `typeName`, `familyName` and
`isType`. Lists show at most 50 elements by default, but `counts` is always complete.

A shortened example:

```json
{
  "runId": "3f9a1c2b7d4e",
  "mode": "dry_run",
  "status": "success",
  "committed": false,
  "out": 512345,
  "warnings": [],
  "changes": {
    "counts": {"added": 1, "modified": 0, "deleted": 0},
    "added": [{"id": 512345, "name": "Generic - 8\"", "category": "Walls", "class": "Wall", "isType": false}],
    "modified": [], "deleted": [], "truncated": false
  },
  "changeSummaryByCategory": {
    "instances": {"Walls": {"added": 1, "modified": 0, "deleted": 0}}, "types": {}, "ignored": 0
  },
  "notes": []
}
```

### Warnings and dialogs

- Revit **warnings** are recorded and dismissed. They do not stop a run, so check them before you
  commit.
- Revit **errors** roll back the transaction they belong to. A commit is then rolled back completely.
- **Dialogs** are answered with Cancel or Close and recorded. A commit that needed such an
  automatic answer is not kept, unless you listed the dialog in `dialogAutoAnswers`.

## Limits

| Limit | Value |
|---|---|
| Runs at a time per Revit | 1; others wait in a queue |
| Time per run | 300 s by default, and at most the configured `maxRunSeconds` |
| Request size | 2 MB |
| `OUT` | 200 KB |
| `stdout`, `stderr` | about 1 MB each |

A single long Revit operation, such as a large export, cannot be interrupted. The time limit then
takes effect when that operation returns.

Not rolled back: files a script writes, exports, network calls, and changes to the selection or
active view. Saving, synchronising or closing the target model from a script is not supported.

## Undo and saving

`undo_last_commit` uses Revit's own Undo, one commit at a time, and reports success only when Revit
confirms it. It refuses when:

- something else changed the document after the commit, by a person or another tool;
- the commit is in a document that is not active in Revit;
- an earlier undo is still waiting.

`list_revit_sessions` shows in advance how many commits can be undone, and why not when none can.

## The run log

Every run is stored in `%LOCALAPPDATA%\RevitScriptRunner\runs\<time>-<runId>\`:

| File | Content |
|---|---|
| `script.py` | The exact script that ran |
| `request.json` | Inputs and options, without the access token |
| `result.json` | The result |
| `changes_full.json` | Every changed element id, when anything changed |

These files can contain project data. They are not deleted automatically; remove old folders when
you no longer need them.
