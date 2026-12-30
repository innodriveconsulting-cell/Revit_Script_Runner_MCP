# Safety settings

Settings are read from `%LOCALAPPDATA%\RevitScriptRunner\config.json`. The file is optional: without
it, the defaults below apply.

- It is read for every run, so changes work without restarting Revit.
- Comments (`//`) and trailing commas are allowed.
- If the file is invalid, every run is refused with the reason, and `ping` shows it too.
- After changing `requireDryRunBeforeCommit` or `allowInlineCode`, also reconnect the MCP server, so
  that its tool description tells the agent about the rule.

## Ready-made presets

| Preset | Use it for |
|---|---|
| No file (defaults) | Developing scripts on model copies |
| [config.model-work.json](config.model-work.json) | Agents working on project models. Every commit needs a dry run first. |
| [config.example.json](config.example.json) | A commented example of every setting |

To use the model-work preset, run this in the project folder:

```powershell
Copy-Item docs\config.model-work.json "$env:LOCALAPPDATA\RevitScriptRunner\config.json"
```

Then open the copied file and replace the example folder and title patterns with your own. This
command overwrites an existing `config.json`.

For the strictest setup, where an agent can only choose from scripts you have reviewed, set
`allowInlineCode` to `false` and list your script library in `allowedScriptFolders`. Make sure the
agent cannot write to that folder.

## All settings

| Setting | Default | Meaning |
|---|---|---|
| `allowInlineCode` | `true` | Agents may send script text. When `false`, only files from allowed folders run. |
| `allowedScriptFolders` | `[]` | Folders (full paths) from which `path` scripts may run. Empty means none. Links and `..` are resolved before the check. |
| `blockedDocumentTitlePatterns` | `[]` | Title patterns with `*` and `?`. Matching documents can be dry-run but never committed. |
| `requireDryRunBeforeCommit` | `false` | A commit needs a successful dry run of the same script, inputs and document in the last 30 minutes. `commit_dry_run` meets this rule. |
| `maxChangedElements` | `5000` | A commit that adds, modifies and deletes more elements than this in total is rolled back. |
| `maxRunSeconds` | `300` | Upper limit for `timeout_s`, 1 to 86400. A higher request is lowered to this value. |
| `maxMemoryGrowthMb` | `2048` | Upper limit for `max_memory_mb`, 64 to 16384. |
| `queueWaitSeconds` | `60` | How long a request waits for Revit to become idle, 1 to 600. |
| `maxListedChanges` | `50` | Elements listed per kind of change in a result, 0 to 10000. Totals are always complete. |
| `dialogAutoAnswers` | `{}` | Answers for Revit dialogs you know are safe, by dialog id. |

### Answering known dialogs

When a run stops because of a dialog, its `id` is in the result's `dialogs` list. If a particular
answer is always safe, add it:

```json
{ "dialogAutoAnswers": { "TaskDialog_Example_Id": 1 } }
```

The numbers are Windows button codes: 1 OK, 2 Cancel, 6 Yes, 7 No, 8 Close.

## Using another data folder

The environment variable `REVIT_SCRIPT_RUNNER_HOME` moves settings, sessions, the run log and logs to
another folder. Set it for both Revit and the MCP server. This is mainly useful for testing.
