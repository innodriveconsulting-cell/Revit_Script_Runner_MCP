"""Tests for finding and choosing Revit sessions."""

from __future__ import annotations

from pathlib import Path

import pytest

from conftest import write_session
from script_runner_mcp.session_discovery import (
    HOME_OVERRIDE_VARIABLE,
    SessionError,
    discover_sessions,
    runner_home,
    select_session,
)


def test_discovers_live_sessions_newest_first(tmp_path: Path) -> None:
    write_session(tmp_path, 101, startedUtc="2026-12-07T09:00:00Z")
    write_session(tmp_path, 102, startedUtc="2026-12-07T11:00:00Z")
    sessions = discover_sessions(tmp_path, alive=lambda pid: True)
    assert [s.pid for s in sessions] == [102, 101]


def test_skips_dead_processes_and_broken_files(tmp_path: Path) -> None:
    write_session(tmp_path, 201)
    write_session(tmp_path, 202)
    (tmp_path / "sessions" / "203.json").write_text("{not json", encoding="utf-8")
    (tmp_path / "sessions" / "204.json").write_text('{"pid": 204}', encoding="utf-8")
    sessions = discover_sessions(tmp_path, alive=lambda pid: pid == 202)
    assert [s.pid for s in sessions] == [202]


def test_missing_folder_means_no_sessions(tmp_path: Path) -> None:
    assert discover_sessions(tmp_path / "nothing", alive=lambda pid: True) == []


def test_token_is_not_in_repr_or_description(tmp_path: Path) -> None:
    write_session(tmp_path, 301)
    found = discover_sessions(tmp_path, alive=lambda pid: True)[0]
    assert "token-301" not in repr(found)
    assert "token-301" not in str(found.describe())


def test_select_requires_pid_when_several(tmp_path: Path) -> None:
    write_session(tmp_path, 401)
    write_session(tmp_path, 402)
    sessions = discover_sessions(tmp_path, alive=lambda pid: True)
    with pytest.raises(SessionError, match="Several Revit sessions"):
        select_session(sessions, None)
    assert select_session(sessions, 402).pid == 402
    with pytest.raises(SessionError, match="No Script Runner session with pid 999"):
        select_session(sessions, 999)


def test_select_with_no_sessions_explains_next_step() -> None:
    with pytest.raises(SessionError, match="Listener"):
        select_session([], None)


def test_home_override(monkeypatch: pytest.MonkeyPatch, tmp_path: Path) -> None:
    monkeypatch.setenv(HOME_OVERRIDE_VARIABLE, str(tmp_path))
    assert runner_home() == tmp_path
