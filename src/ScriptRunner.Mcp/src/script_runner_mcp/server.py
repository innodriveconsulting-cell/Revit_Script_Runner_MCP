"""Stdio MCP server exposing Revit Script Runner tools."""

from __future__ import annotations

import json
from typing import Annotated, Any, Literal

from mcp.server.mcpserver import MCPServer
from mcp.server.mcpserver.exceptions import ToolError
from mcp.types import ToolAnnotations
from pydantic import Field

from . import __version__
from .guide import GUIDE
from .pipe_client import RunnerError, call_async
from .run_log import RunLogError, get_run, list_runs
from .session_discovery import SessionError, discover_sessions, runner_home, select_session

QUEUE_WAIT_SECONDS = 60

INSTRUCTIONS = (
    "Revit Script Runner "
    + __version__
    + " runs Python scripts inside a running Revit with dry run and automatic rollback. "
    "Use run_script with mode dry_run before commit for anything that changes the model. "
    "Call get_guide (or read the script_runner_guide prompt or resource) for the full contract. "
    "Use Autodesk's "
    "Revit MCP to read the model."
)

PING_DESCRIPTION = """Checks that a Revit session with the Script Runner add-in is reachable and \
reports its state.

Use when: before other calls, after an error mentioning the pipe or a timeout, or to see whether \
Revit is busy running something.
Do not use: to list open documents (use list_revit_sessions).

Returns: runnerVersion, protocolVersion, revitVersion, engine, state ("idle" or "busy"), \
pendingJobs, pid, unsavedRunnerCommits (runner commits not yet saved, all documents), config, \
and configHint when commits need no prior dry run. Answers even while Revit is busy.

Errors:
- "No running Revit with Script Runner": start Revit with the add-in; the ribbon's Listener \
button must say Running.
- "Several Revit sessions are running": pass `session` with a pid from list_revit_sessions.
- "Unauthorized": the session file is stale; restart the listener from the ribbon.
- "protocol": the add-in and this MCP server versions differ; install matching versions."""

LIST_SESSIONS_DESCRIPTION = """Lists every running Revit that has the Script Runner listener, \
with the documents open in each.

Use when: you need a session pid to target, or the titles of open documents.
Do not use: to read model content (use Autodesk's Revit MCP tools).

Returns: a list of sessions, each with pid, revitVersion, runnerVersion, protocolVersion, \
activeDocument, startedUtc, state, and documents (title, path, isActive, isFamilyDocument, \
isLinked, isWorkshared, isModified, lastSavedUtc, unsavedRunnerCommits, runnerUndo \
{undoableCommits, lastRunId, blockedReason}). A session that cannot answer has an `error` \
field instead.

Errors:
- Empty list: no Revit with the add-in is running.
- error "Revit busy": a dialog or command is open in Revit; retry later or raise wait_seconds.
- error "pipe does not exist": that Revit closed; ignore it."""

_RUN_SCRIPT_BASE = """Runs a Python script (IronPython 3.4, Revit API) in the running Revit inside \
one undoable transaction group.

Use when: creating, modifying, deleting or analysing elements with the Revit API.
Do not use: for simple reads Autodesk's Revit MCP already offers.

Modes: "dry_run" runs, reports what would change, then rolls everything back; use it first for \
model changes. "commit" keeps changes only if script and Revit both succeed; any error rolls \
everything back.

Script contract: globals doc, uidoc, uiapp, app, IN (= inputs), OUT, UnwrapElement; Dynamo \
RevitServices works. Set OUT to the value to return. Open and commit your own Transactions. No UI \
or input(). Call depth max 50. Warnings are recorded and dismissed; Revit errors and (in commit) \
dialogs fail the run. Details: get_guide.

Returns: runId, status, committed, out, stdout, stderr, traceback, warnings, dialogs, changes \
(counts; up to 50 described elements per kind; all ids: get_run full=true), \
changeSummaryByCategory (instances, types), partial, failedTransactions, notes, document.

Next step by status: success: check change counts match intent, then commit_dry_run with this \
runId (no need to resend); script_error: fix \
the line named in traceback; revit_error: read warnings and notes; timeout: split the work or \
raise timeout_s; rejected: nothing kept, read notes (busy, document, config). File \
writes are not rolled back."""


def _config_note() -> str:
    """Describe config rules that change how run_script must be used on this computer."""
    try:
        text = (runner_home() / "config.json").read_text(encoding="utf-8")
        lines = [line for line in text.splitlines() if not line.strip().startswith("//")]
        config = json.loads("\n".join(lines))
    except (OSError, ValueError, SessionError):
        return ""
    notes = []
    if config.get("requireDryRunBeforeCommit"):
        notes.append("commit needs a matching successful dry_run from the last 30 min.")
    if config.get("allowInlineCode") is False:
        notes.append("inline code is off: use path (allowed folders only).")
    return ("\n\nConfig: " + " ".join(notes)) if notes else ""


RUN_SCRIPT_DESCRIPTION = _RUN_SCRIPT_BASE + _config_note()

COMMIT_DRY_RUN_DESCRIPTION = """Commits exactly what a successful dry run checked: the same \
script, inputs, document and limits, kept by Revit for this purpose. The script is not sent again.

Use when: a run_script dry_run returned status success and its changes are what you intended.
Do not use: after changing the script or inputs (dry-run the new version first).

Returns: the same result object as run_script, with mode "commit" and fromDryRun set to the dry \
run's id. Config rules, the change limit and the all-or-nothing rollback apply as for run_script.

Refusals (status "rejected", read notes):
- the dry run is unknown, failed, older than 30 min, already committed, or from before Revit \
restarted: dry-run again;
- the script file (path runs) changed since the dry run."""

# Time limit of each dry run this server started, so commit_dry_run waits long enough.
_dry_run_timeouts: dict[str, int] = {}

UNDO_DESCRIPTION = """Undoes the newest commits made by the runner (run_script or \
commit_dry_run) on the active document, one at a time, using Revit's own Undo.

Use when: committed runs turned out wrong and nothing else has changed the document since. Check \
list_revit_sessions first: each document's runnerUndo.undoableCommits says how many can be undone.
Do not use: to undo the user's own edits; after another tool or the user changed the document, \
earlier commits cannot be undone here (it refuses).

Returns: {undone (all requested were undone), undoneCount, undoneRunIds, runId, message}. Each \
undo counts only when Revit confirms it.

Refusals (read message): nothing to undo; the document changed after the commit; the commit is \
in another document (ask the user to make it active); an earlier undo still pending; not \
confirmed within 30 s (a dialog or command may be open: ask the user to check Revit)."""

GET_RUN_DESCRIPTION = """Returns the stored result and script text of an earlier run_script call.

Use when: a run_script call timed out on your side or you need an earlier result again.
Do not use: to start a run (use run_script).

Returns: {result (same shape as run_script), script, folder}. With full=true, \
result.changes.allIds has every added, modified and deleted id (the result lists at most \
maxListedChanges per kind). Works even when Revit is closed.

Errors: "No run with id": check the id with list_runs."""

LIST_RUNS_DESCRIPTION = """Lists recent run_script calls on this computer, newest first.

Use when: you need a runId, or to review what was run and kept.
Do not use: to get full details (use get_run).

Returns: list of {runId, timeUtc, mode, status, committed, durationMs, document, scriptName}. \
Works even when Revit is closed."""

SessionPid = Annotated[
    int | None,
    Field(
        description=(
            "Process id of the Revit session to use, from list_revit_sessions. Leave out when "
            "exactly one Revit is running."
        ),
        examples=[12345],
        ge=1,
    ),
]

WaitSeconds = Annotated[
    float,
    Field(
        description=(
            "How long to wait for each Revit to become idle before reporting it as busy, in "
            "seconds (1 to 120)."
        ),
        examples=[10],
        ge=1,
        le=120,
    ),
]

server: MCPServer[Any] = MCPServer(
    name="revit-script-runner",
    title="Revit Script Runner",
    instructions=INSTRUCTIONS,
    version=__version__,
)


def _target(session: int | None) -> Any:
    try:
        return select_session(discover_sessions(), session)
    except SessionError as error:
        raise ToolError(str(error)) from error


@server.tool(
    name="ping",
    description=PING_DESCRIPTION,
    annotations=ToolAnnotations(title="Ping Revit", read_only_hint=True, open_world_hint=False),
)
async def ping(session: SessionPid = None) -> dict[str, Any]:
    """Return the add-in status of one Revit session."""
    try:
        result: dict[str, Any] = await call_async(_target(session), "ping", timeout_s=15)
        return result
    except RunnerError as error:
        raise ToolError(str(error)) from error


@server.tool(
    name="list_revit_sessions",
    description=LIST_SESSIONS_DESCRIPTION,
    annotations=ToolAnnotations(
        title="List Revit sessions", read_only_hint=True, open_world_hint=False
    ),
)
async def list_revit_sessions(wait_seconds: WaitSeconds = 10) -> list[dict[str, Any]]:
    """Return every live session with its state and open documents."""
    try:
        sessions = discover_sessions()
    except SessionError as error:
        raise ToolError(str(error)) from error

    results: list[dict[str, Any]] = []
    for item in sessions:
        entry = item.describe()
        try:
            status = await call_async(item, "ping", timeout_s=15)
            entry["state"] = status.get("state")
            documents = await call_async(
                item, "list_documents", {"waitSeconds": wait_seconds}, timeout_s=wait_seconds + 15
            )
            entry["documents"] = documents.get("documents", [])
        except RunnerError as error:
            entry["error"] = str(error)
        results.append(entry)
    return results


@server.tool(
    name="run_script",
    description=RUN_SCRIPT_DESCRIPTION,
    annotations=ToolAnnotations(
        title="Run script in Revit",
        read_only_hint=False,
        destructive_hint=True,
        idempotent_hint=False,
        open_world_hint=False,
    ),
)
async def run_script(
    mode: Annotated[
        Literal["dry_run", "commit"],
        Field(
            description=(
                '"dry_run": run, report changes, roll everything back. "commit": keep the '
                "changes if the run succeeds; any error rolls everything back."
            ),
            examples=["dry_run"],
        ),
    ],
    code: Annotated[
        str | None,
        Field(
            description=(
                "The Python script text. Set OUT to the value to return. Send this or `path`, "
                "not both."
            ),
            examples=["from Autodesk.Revit.DB import *\nOUT = doc.Title"],
        ),
    ] = None,
    path: Annotated[
        str | None,
        Field(
            description=(
                "Full path of a .py file on this computer to run instead of `code`. Only scripts "
                "inside the allowedScriptFolders of the runner's config.json are accepted."
            ),
            examples=[r"C:\Scripts\report_rooms.py"],
        ),
    ] = None,
    inputs: Annotated[
        list[Any] | None,
        Field(
            description="Values given to the script as the list IN (str, number, list, dict).",
            examples=[["Level 1", 3]],
        ),
    ] = None,
    timeout_s: Annotated[
        int,
        Field(
            description=(
                "Time limit for the script in seconds (1 to 3600). Python code is stopped at the "
                "limit; a single long Revit API call finishes first."
            ),
            examples=[300],
            ge=1,
            le=3600,
        ),
    ] = 300,
    document: Annotated[
        str | None,
        Field(
            description=(
                "Exact title of the open document to run against (see list_revit_sessions). "
                "Leave out for the active document."
            ),
            examples=["Project Model"],
        ),
    ] = None,
    script_name: Annotated[
        str | None,
        Field(
            description="Name shown in tracebacks and the run log, for example create_walls.py.",
            examples=["create_walls.py"],
        ),
    ] = None,
    max_memory_mb: Annotated[
        int,
        Field(
            description=(
                "Stop the script if Revit's managed memory grows by more than this many MB "
                "(64 to 16384)."
            ),
            examples=[2048],
            ge=64,
            le=16384,
        ),
    ] = 2048,
    session: SessionPid = None,
) -> dict[str, Any]:
    """Run a script in Revit and return the full result object."""
    params: dict[str, Any] = {
        "mode": mode,
        "timeout_s": timeout_s,
        "inputs": inputs or [],
        "max_memory_mb": max_memory_mb,
    }
    for key, value in (
        ("code", code),
        ("path", path),
        ("document", document),
        ("script_name", script_name),
    ):
        if value is not None:
            params[key] = value
    params["queueWaitSeconds"] = QUEUE_WAIT_SECONDS
    try:
        result: dict[str, Any] = await call_async(
            _target(session), "run_script", params, timeout_s=timeout_s + QUEUE_WAIT_SECONDS + 60
        )
        if mode == "dry_run" and isinstance(result.get("runId"), str):
            _dry_run_timeouts[result["runId"]] = timeout_s
        return result
    except RunnerError as error:
        raise ToolError(
            f"{error} If the run may have started, call list_runs and get_run to see its result."
        ) from error


@server.tool(
    name="commit_dry_run",
    description=COMMIT_DRY_RUN_DESCRIPTION,
    annotations=ToolAnnotations(
        title="Commit a checked dry run",
        read_only_hint=False,
        destructive_hint=True,
        idempotent_hint=False,
        open_world_hint=False,
    ),
)
async def commit_dry_run(
    run_id: Annotated[
        str,
        Field(
            description="The runId of a successful run_script dry_run.",
            examples=["3f9a1c2b7d4e"],
        ),
    ],
    session: SessionPid = None,
) -> dict[str, Any]:
    """Commit the stored request of a successful dry run."""
    # The add-in applies the dry run's own time limit; when unknown here, allow the largest one.
    limit = _dry_run_timeouts.get(run_id, 3600)
    try:
        result: dict[str, Any] = await call_async(
            _target(session),
            "commit_dry_run",
            {"run_id": run_id, "queueWaitSeconds": QUEUE_WAIT_SECONDS},
            timeout_s=limit + QUEUE_WAIT_SECONDS + 60,
        )
        if result.get("committed"):
            _dry_run_timeouts.pop(run_id, None)
        return result
    except RunnerError as error:
        raise ToolError(
            f"{error} If the commit may have started, call list_runs and get_run to see its result."
        ) from error


@server.tool(
    name="undo_last_commit",
    description=UNDO_DESCRIPTION,
    annotations=ToolAnnotations(
        title="Undo runner commits",
        read_only_hint=False,
        destructive_hint=True,
        open_world_hint=False,
    ),
)
async def undo_last_commit(
    count: Annotated[
        int,
        Field(
            description=(
                "How many of the runner's newest commits to undo, newest first (1 to 10). Stops at "
                "the first one that cannot be undone."
            ),
            examples=[1],
            ge=1,
            le=10,
        ),
    ] = 1,
    session: SessionPid = None,
) -> dict[str, Any]:
    """Undo the runner's newest commits while each is still the document's last change."""
    try:
        result: dict[str, Any] = await call_async(
            _target(session), "undo_last_commit", {"count": count}, timeout_s=60 * count + 30
        )
        return result
    except RunnerError as error:
        raise ToolError(str(error)) from error


@server.tool(
    name="get_run",
    description=GET_RUN_DESCRIPTION,
    annotations=ToolAnnotations(title="Get run result", read_only_hint=True, open_world_hint=False),
)
async def get_run_tool(
    run_id: Annotated[
        str,
        Field(
            description="The runId returned by run_script or list_runs.", examples=["3f9a1c2b7d4e"]
        ),
    ],
    full: Annotated[
        bool,
        Field(
            description=(
                "Also return every changed id (changes.allIds), not only the listed ones. Can be "
                "long: use only when the counts are not enough."
            ),
            examples=[False],
        ),
    ] = False,
) -> dict[str, Any]:
    """Return one stored run."""
    try:
        return get_run(run_id, full=full)
    except (RunLogError, SessionError) as error:
        raise ToolError(str(error)) from error


@server.tool(
    name="list_runs",
    description=LIST_RUNS_DESCRIPTION,
    annotations=ToolAnnotations(title="List runs", read_only_hint=True, open_world_hint=False),
)
async def list_runs_tool(
    limit: Annotated[
        int,
        Field(
            description="How many recent runs to return (1 to 200).", examples=[20], ge=1, le=200
        ),
    ] = 20,
) -> list[dict[str, Any]]:
    """Return recent runs."""
    try:
        return list_runs(limit)
    except SessionError as error:
        raise ToolError(str(error)) from error


GET_GUIDE_DESCRIPTION = """Returns the Script Runner guide: the work loop (dry run, check, \
commit_dry_run), status values, result fields, script contract, limits, undo and Dynamo notes.

Use when: before the first run_script in a conversation, or when a result field or status is \
unclear. The same text is offered as the script_runner_guide prompt and resource, which some \
clients do not show.
Do not use: to read the model (use Autodesk's Revit MCP tools).

Returns: the guide as Markdown text. Needs no running Revit."""


@server.tool(
    name="get_guide",
    description=GET_GUIDE_DESCRIPTION,
    annotations=ToolAnnotations(title="Get guide", read_only_hint=True, open_world_hint=False),
)
async def get_guide() -> str:
    """Return the guide text."""
    return GUIDE


@server.prompt(
    name="script_runner_guide",
    title="Revit Script Runner guide",
    description="How to write, test and commit scripts with run_script.",
)
def script_runner_guide_prompt() -> str:
    """Return the guide as a prompt."""
    return GUIDE


@server.resource(
    "guide://script_runner_guide",
    name="script_runner_guide",
    title="Revit Script Runner guide",
    description="How to write, test and commit scripts with run_script.",
    mime_type="text/markdown",
)
def script_runner_guide_resource() -> str:
    """Return the guide as a resource."""
    return GUIDE


def main() -> None:
    """Run the server on stdio."""
    server.run("stdio")


if __name__ == "__main__":
    main()
