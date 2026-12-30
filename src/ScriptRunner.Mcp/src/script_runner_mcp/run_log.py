"""Read the run log the add-in writes under <runner home>/runs."""

from __future__ import annotations

import json
import re
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from .session_discovery import runner_home

_FOLDER = re.compile(r"^(\d{8}-\d{6})-([0-9a-f]{12})$")


class RunLogError(Exception):
    """A run could not be found or read."""


def _runs_dir(home: Path | None) -> Path:
    return (home or runner_home()) / "runs"


def _read_json(path: Path) -> dict[str, Any]:
    data: dict[str, Any] = json.loads(path.read_text(encoding="utf-8"))
    return data


def get_run(run_id: str, home: Path | None = None, full: bool = False) -> dict[str, Any]:
    """Return the stored result of one run, plus its script text.

    With ``full``, ``result.changes`` also gets ``allIds``: every added, modified and deleted id
    from ``changes_full.json`` (the result itself lists at most maxListedChanges per kind).
    """
    if not re.fullmatch(r"[0-9a-f]{12}", run_id):
        raise RunLogError(f"'{run_id}' is not a run id; run ids are 12 lowercase hex characters.")
    matches = sorted(_runs_dir(home).glob(f"*-{run_id}"))
    if not matches:
        raise RunLogError(f"No run with id {run_id}. Call list_runs to see recent runs.")
    folder = matches[-1]
    try:
        result = _read_json(folder / "result.json")
    except (OSError, ValueError) as error:
        raise RunLogError(
            f"Run {run_id} exists but its result.json is unreadable: {error}"
        ) from error
    if full:
        _add_all_ids(result, folder, run_id)
    script = folder / "script.py"
    return {
        "result": result,
        "script": script.read_text(encoding="utf-8") if script.exists() else None,
        "folder": str(folder),
    }


def _add_all_ids(result: dict[str, Any], folder: Path, run_id: str) -> None:
    changes = result.get("changes")
    if not isinstance(changes, dict):
        return
    path = folder / "changes_full.json"
    if not path.exists():
        changes["allIds"] = None
        changes["allIdsNote"] = (
            f"Run {run_id} has no changes_full.json: it changed nothing or ran on an older version."
        )
        return
    try:
        changes["allIds"] = _read_json(path)
    except (OSError, ValueError) as error:
        raise RunLogError(f"Run {run_id}: changes_full.json is unreadable: {error}") from error


def list_runs(limit: int = 20, home: Path | None = None) -> list[dict[str, Any]]:
    """Return a summary of the most recent runs, newest first."""
    runs_dir = _runs_dir(home)
    if not runs_dir.is_dir():
        return []
    folders = sorted(
        (p for p in runs_dir.iterdir() if p.is_dir() and _FOLDER.match(p.name)),
        key=lambda p: p.name,
        reverse=True,
    )
    summaries: list[dict[str, Any]] = []
    for folder in folders[:limit]:
        match = _FOLDER.match(folder.name)
        assert match is not None
        stamp = datetime.strptime(match.group(1), "%Y%m%d-%H%M%S").replace(tzinfo=UTC)
        summary: dict[str, Any] = {"runId": match.group(2), "timeUtc": stamp.isoformat()}
        try:
            result = _read_json(folder / "result.json")
            request = _read_json(folder / "request.json")
            summary.update(
                mode=result.get("mode"),
                status=result.get("status"),
                committed=result.get("committed"),
                durationMs=result.get("durationMs"),
                document=(result.get("document") or {}).get("title"),
                scriptName=request.get("script_name") or request.get("path") or "inline_script.py",
            )
        except (OSError, ValueError) as error:
            summary["error"] = f"unreadable run files: {error}"
        summaries.append(summary)
    return summaries
