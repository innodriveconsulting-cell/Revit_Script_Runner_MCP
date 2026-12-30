"""The add-in and the MCP server must carry the same version (docs/ARCHITECTURE.md)."""

from __future__ import annotations

import re
import tomllib
from pathlib import Path

import script_runner_mcp

REPO = Path(__file__).resolve().parents[2]


def test_versions_match() -> None:
    props = (REPO / "Directory.Build.props").read_text(encoding="utf-8")
    match = re.search(r"<Version>([^<]+)</Version>", props)
    assert match is not None
    pyproject = tomllib.loads((REPO / "src/ScriptRunner.Mcp/pyproject.toml").read_text("utf-8"))
    assert match.group(1) == pyproject["project"]["version"] == script_runner_mcp.__version__


def test_protocol_versions_match() -> None:
    info = (REPO / "src/ScriptRunner.Core/RunnerInfo.cs").read_text(encoding="utf-8")
    match = re.search(r"ProtocolVersion = (\d+);", info)
    assert match is not None
    assert int(match.group(1)) == script_runner_mcp.PROTOCOL_VERSION
