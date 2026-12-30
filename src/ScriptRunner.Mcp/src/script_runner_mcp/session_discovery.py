"""Find running Revit sessions from the session files the add-in writes."""

from __future__ import annotations

import ctypes
import json
import os
import sys
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

HOME_OVERRIDE_VARIABLE = "REVIT_SCRIPT_RUNNER_HOME"


class SessionError(Exception):
    """No usable Revit session matches the request."""


@dataclass(frozen=True)
class Session:
    """One running Revit with the Script Runner listener."""

    pid: int
    pipe: str
    token: str = field(repr=False)
    revit_version: str
    runner_version: str
    protocol_version: int
    document_title: str | None
    started_utc: str
    file: Path

    def describe(self) -> dict[str, Any]:
        """Return the session as a JSON-safe dict without the token."""
        return {
            "pid": self.pid,
            "revitVersion": self.revit_version,
            "runnerVersion": self.runner_version,
            "protocolVersion": self.protocol_version,
            "activeDocument": self.document_title,
            "startedUtc": self.started_utc,
        }


def runner_home() -> Path:
    """Return the runner folder: the override variable, else %LOCALAPPDATA%\\RevitScriptRunner."""
    override = os.environ.get(HOME_OVERRIDE_VARIABLE)
    if override:
        return Path(override)
    local = os.environ.get("LOCALAPPDATA")
    if not local:
        raise SessionError("LOCALAPPDATA is not set; cannot locate Revit Script Runner sessions.")
    return Path(local) / "RevitScriptRunner"


def is_process_alive(pid: int) -> bool:
    """Return True when a process with this id is running (Windows)."""
    if sys.platform != "win32":
        return False
    process_query_limited_information = 0x1000
    still_active = 259
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    handle = kernel32.OpenProcess(process_query_limited_information, False, pid)
    if not handle:
        return False
    try:
        exit_code = ctypes.c_ulong()
        if not kernel32.GetExitCodeProcess(handle, ctypes.byref(exit_code)):
            return False
        return exit_code.value == still_active
    finally:
        kernel32.CloseHandle(handle)


def _parse(path: Path) -> Session | None:
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
        return Session(
            pid=int(data["pid"]),
            pipe=str(data["pipe"]),
            token=str(data["token"]),
            revit_version=str(data["revitVersion"]),
            runner_version=str(data["runnerVersion"]),
            protocol_version=int(data["protocolVersion"]),
            document_title=data.get("documentTitle"),
            started_utc=str(data["startedUtc"]),
            file=path,
        )
    except (OSError, ValueError, KeyError, TypeError):
        return None


def discover_sessions(
    home: Path | None = None,
    alive: Callable[[int], bool] = is_process_alive,
) -> list[Session]:
    """Return live sessions, newest first. Unreadable files and dead processes are skipped."""
    sessions_dir = (home or runner_home()) / "sessions"
    if not sessions_dir.is_dir():
        return []
    found = [s for s in (_parse(p) for p in sessions_dir.glob("*.json")) if s is not None]
    live = [s for s in found if alive(s.pid)]
    return sorted(live, key=lambda s: s.started_utc, reverse=True)


def select_session(sessions: list[Session], pid: int | None) -> Session:
    """Pick the session for a tool call, or raise SessionError with what to do next."""
    if not sessions:
        raise SessionError(
            "No running Revit with Script Runner was found. Start Revit with the add-in installed "
            "and check that the 'Listener' button on the Script Runner ribbon panel says Running."
        )
    if pid is not None:
        for session in sessions:
            if session.pid == pid:
                return session
        raise SessionError(
            f"No Script Runner session with pid {pid}. Running sessions: "
            + ", ".join(str(s.pid) for s in sessions)
            + ". Call list_revit_sessions to see them."
        )
    if len(sessions) > 1:
        raise SessionError(
            "Several Revit sessions are running ("
            + ", ".join(str(s.pid) for s in sessions)
            + "). Pass 'session' with the pid of the one to use; list_revit_sessions shows them."
        )
    return sessions[0]
