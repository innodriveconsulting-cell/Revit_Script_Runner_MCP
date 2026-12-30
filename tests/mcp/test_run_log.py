"""Tests for reading the run log."""

from __future__ import annotations

import json
from pathlib import Path

import pytest

from script_runner_mcp.run_log import RunLogError, get_run, list_runs


def write_run(home: Path, stamp: str, run_id: str, status: str, script_name: str | None) -> None:
    folder = home / "runs" / f"{stamp}-{run_id}"
    folder.mkdir(parents=True)
    (folder / "script.py").write_text("OUT = 1\n", encoding="utf-8")
    request = {"mode": "dry_run", "runId": run_id}
    if script_name:
        request["script_name"] = script_name
    (folder / "request.json").write_text(json.dumps(request), encoding="utf-8")
    result = {
        "runId": run_id,
        "mode": "dry_run",
        "status": status,
        "committed": False,
        "durationMs": 12,
        "document": {"title": "Model", "path": ""},
    }
    (folder / "result.json").write_text(json.dumps(result), encoding="utf-8")


def test_list_runs_newest_first_with_limit(tmp_path: Path) -> None:
    write_run(tmp_path, "20261207-100000", "aaaaaaaaaaaa", "success", "a.py")
    write_run(tmp_path, "20261207-110000", "bbbbbbbbbbbb", "script_error", None)
    write_run(tmp_path, "20261207-120000", "cccccccccccc", "success", "c.py")
    runs = list_runs(2, home=tmp_path)
    assert [r["runId"] for r in runs] == ["cccccccccccc", "bbbbbbbbbbbb"]
    assert runs[1]["scriptName"] == "inline_script.py"
    assert runs[0]["timeUtc"].startswith("2026-12-07T12:00:00")


def test_get_run_returns_result_and_script(tmp_path: Path) -> None:
    write_run(tmp_path, "20261207-100000", "aaaaaaaaaaaa", "success", "a.py")
    run = get_run("aaaaaaaaaaaa", home=tmp_path)
    assert run["result"]["status"] == "success"
    assert run["script"] == "OUT = 1\n"


def test_get_run_validates_and_reports_missing(tmp_path: Path) -> None:
    with pytest.raises(RunLogError, match="not a run id"):
        get_run("../../etc", home=tmp_path)
    with pytest.raises(RunLogError, match="list_runs"):
        get_run("dddddddddddd", home=tmp_path)


def test_no_runs_folder_means_empty_list(tmp_path: Path) -> None:
    assert list_runs(home=tmp_path) == []


def test_get_run_full_adds_every_changed_id(tmp_path: Path) -> None:
    write_run(tmp_path, "20261208-100000", "dddddddddddd", "success", None)
    folder = tmp_path / "runs" / "20261208-100000-dddddddddddd"
    result = json.loads((folder / "result.json").read_text(encoding="utf-8"))
    result["changes"] = {"counts": {"added": 0, "modified": 3, "deleted": 0}, "modified": []}
    (folder / "result.json").write_text(json.dumps(result), encoding="utf-8")

    assert "allIds" not in get_run("dddddddddddd", home=tmp_path)["result"]["changes"]
    missing = get_run("dddddddddddd", home=tmp_path, full=True)["result"]["changes"]
    assert missing["allIds"] is None
    assert "changes_full.json" in missing["allIdsNote"]

    ids = {"added": [], "modified": [1, 2, 3], "deleted": []}
    (folder / "changes_full.json").write_text(json.dumps(ids), encoding="utf-8")
    full = get_run("dddddddddddd", home=tmp_path, full=True)["result"]["changes"]
    assert full["allIds"]["modified"] == [1, 2, 3]
