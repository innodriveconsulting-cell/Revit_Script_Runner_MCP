"""Cross-language test: the Python client against the real C# listener in the dev host."""

from __future__ import annotations

import json
import os
import subprocess
import time
from collections.abc import Iterator
from dataclasses import replace
from pathlib import Path

import pytest

from script_runner_mcp import PROTOCOL_VERSION, __version__
from script_runner_mcp.pipe_client import RunnerError, call
from script_runner_mcp.session_discovery import HOME_OVERRIDE_VARIABLE, Session, discover_sessions

REPO = Path(__file__).resolve().parents[2]
DEV_HOST = REPO / "tools/ScriptRunner.DevHost/bin/Release/net10.0-windows/ScriptRunner.DevHost.exe"

pytestmark = pytest.mark.skipif(
    not DEV_HOST.exists(),
    reason="build the dev host first: dotnet build ScriptRunner.slnx -c Release",
)


@pytest.fixture
def dev_session(tmp_path: Path) -> Iterator[Session]:
    env = {**os.environ, HOME_OVERRIDE_VARIABLE: str(tmp_path)}
    process = subprocess.Popen(
        [str(DEV_HOST)], env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
    )
    try:
        deadline = time.monotonic() + 20
        sessions: list[Session] = []
        while time.monotonic() < deadline and not sessions:
            sessions = discover_sessions(tmp_path)
            time.sleep(0.1)
        assert sessions, "dev host did not write a session file"
        yield sessions[0]
    finally:
        process.kill()
        process.wait(timeout=10)


def test_ping_and_list_documents(dev_session: Session) -> None:
    status = call(dev_session, "ping")
    assert status["runnerVersion"] == __version__
    assert status["protocolVersion"] == PROTOCOL_VERSION
    documents = call(dev_session, "list_documents", {"waitSeconds": 5})["documents"]
    assert documents[0]["title"] == "DevHost Model"
    assert status["unsavedRunnerCommits"] == 0
    assert documents[0]["isModified"] is False
    assert documents[0]["unsavedRunnerCommits"] == 0


def test_wrong_token_is_rejected(dev_session: Session) -> None:
    with pytest.raises(RunnerError) as caught:
        call(replace(dev_session, token="wrong"), "ping")
    assert caught.value.code == -32001


def test_run_script_returns_out_stdout_and_logs(dev_session: Session) -> None:
    result = call(
        dev_session,
        "run_script",
        {"code": "print('hi')\nOUT = [IN[0] * 2, 'ok']\n", "mode": "dry_run", "inputs": [21]},
    )
    assert result["status"] == "success"
    assert result["out"] == [42, "ok"]
    assert result["stdout"].strip() == "hi"
    assert result["runnerVersion"] == __version__
    assert result["engine"].startswith("IronPython 3.4")
    run_folder = next((dev_session.file.parent.parent / "runs").glob(f"*-{result['runId']}"))
    assert (run_folder / "result.json").exists()
    assert dev_session.token not in (run_folder / "request.json").read_text(encoding="utf-8")


def test_run_script_error_reports_traceback_line(dev_session: Session) -> None:
    result = call(
        dev_session,
        "run_script",
        {
            "code": "a = 1\nb = 2\nraise ValueError('broken')\n",
            "mode": "commit",
            "script_name": "err.py",
        },
    )
    assert result["status"] == "script_error"
    assert result["committed"] is False
    assert 'File "err.py", line 3' in result["traceback"]


def test_endless_loop_times_out(dev_session: Session) -> None:
    result = call(
        dev_session,
        "run_script",
        {"code": "while True:\n    pass\n", "mode": "dry_run", "timeout_s": 2},
    )
    assert result["status"] == "timeout"
    assert any("time limit" in note for note in result["notes"])
    assert any("while True" in note for note in result["notes"])  # pre-scan warning


def test_ui_call_is_refused_before_running(dev_session: Session) -> None:
    result = call(
        dev_session,
        "run_script",
        {
            "code": "from Autodesk.Revit.UI import TaskDialog\nTaskDialog.Show('a', 'b')\n",
            "mode": "dry_run",
        },
    )
    assert result["status"] == "rejected"
    assert "line 2" in result["notes"][0]


def test_undo_in_dev_host_is_refused_with_reason(dev_session: Session) -> None:
    result = call(dev_session, "undo_last_commit")
    assert result["undone"] is False
    assert "Dev host" in result["message"]


def test_path_script_needs_allowed_folder(dev_session: Session, tmp_path: Path) -> None:
    script = tmp_path / "scripts" / "hello_file.py"
    script.parent.mkdir()
    script.write_text("OUT = 'from file'\n", encoding="utf-8")
    refused = call(dev_session, "run_script", {"path": str(script), "mode": "dry_run"})
    assert refused["status"] == "rejected"
    config = dev_session.file.parent.parent / "config.json"
    config.write_text(json.dumps({"allowedScriptFolders": [str(script.parent)]}), encoding="utf-8")
    accepted = call(dev_session, "run_script", {"path": str(script), "mode": "dry_run"})
    assert accepted["status"] == "success"
    assert accepted["out"] == "from file"


def test_commit_dry_run_commits_the_checked_script_once(dev_session: Session) -> None:
    dry = call(
        dev_session,
        "run_script",
        {"code": "OUT = IN[0] + 1\n", "mode": "dry_run", "inputs": [41], "timeout_s": 20},
    )
    assert dry["status"] == "success"
    committed = call(dev_session, "commit_dry_run", {"run_id": dry["runId"]})
    assert committed["status"] == "success"
    assert committed["committed"] is True
    assert committed["mode"] == "commit"
    assert committed["fromDryRun"] == dry["runId"]
    assert committed["out"] == 42
    again = call(dev_session, "commit_dry_run", {"run_id": dry["runId"]})
    assert again["status"] == "rejected"
    unknown = call(dev_session, "commit_dry_run", {"run_id": "000000000000"})
    assert unknown["status"] == "rejected"
