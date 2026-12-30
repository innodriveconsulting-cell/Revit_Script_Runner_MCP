"""Shared fixtures for the MCP server tests."""

from __future__ import annotations

import json
from pathlib import Path

import pytest

from script_runner_mcp import PROTOCOL_VERSION
from script_runner_mcp.session_discovery import Session


def write_session(home: Path, pid: int, **overrides: object) -> Path:
    """Write a session file like the add-in does and return its path."""
    sessions = home / "sessions"
    sessions.mkdir(parents=True, exist_ok=True)
    data: dict[str, object] = {
        "pid": pid,
        "pipe": rf"\\.\pipe\RevitScriptRunner-{pid}",
        "token": f"token-{pid}",
        "revitVersion": "2027",
        "runnerVersion": "0.1.0",
        "protocolVersion": PROTOCOL_VERSION,
        "documentTitle": "Model",
        "startedUtc": f"2026-12-07T10:00:{pid % 60:02d}Z",
    }
    data.update(overrides)
    path = sessions / f"{pid}.json"
    path.write_text(json.dumps(data), encoding="utf-8")
    return path


@pytest.fixture
def session(tmp_path: Path) -> Session:
    """A parsed session with the current protocol."""
    file = write_session(tmp_path, 1234)
    return Session(
        pid=1234,
        pipe=r"\\.\pipe\RevitScriptRunner-1234",
        token="token-1234",
        revit_version="2027",
        runner_version="0.1.0",
        protocol_version=PROTOCOL_VERSION,
        document_title="Model",
        started_utc="2026-12-07T10:00:00Z",
        file=file,
    )
