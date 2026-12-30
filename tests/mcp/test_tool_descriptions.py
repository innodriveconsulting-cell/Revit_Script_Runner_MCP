"""Every tool and every input must be described for the agent."""

from __future__ import annotations

import asyncio
import pathlib

import pytest

from script_runner_mcp.server import server

MAX_DESCRIPTION = 1500


def test_every_tool_and_input_has_a_description() -> None:
    tools = asyncio.run(server.list_tools())
    assert tools, "no tools registered"
    for tool in tools:
        assert tool.description and tool.description.strip(), tool.name
        assert len(tool.description) <= MAX_DESCRIPTION, f"{tool.name} description too long"
        properties = tool.input_schema.get("properties", {})
        for name, schema in properties.items():
            assert str(schema.get("description", "")).strip(), (
                f"{tool.name}.{name} has no description"
            )
            assert schema.get("examples"), f"{tool.name}.{name} has no example"


def test_expected_tools_for_this_version() -> None:
    names = {tool.name for tool in asyncio.run(server.list_tools())}
    assert names == {
        "ping",
        "list_revit_sessions",
        "run_script",
        "get_run",
        "list_runs",
        "undo_last_commit",
        "commit_dry_run",
        "get_guide",
    }


def test_guide_is_offered_as_prompt_and_resource() -> None:
    prompts = {p.name for p in asyncio.run(server.list_prompts())}
    resources = {r.name for r in asyncio.run(server.list_resources())}
    assert "script_runner_guide" in prompts
    assert "script_runner_guide" in resources


def test_descriptions_stay_discipline_neutral() -> None:
    # "pipe" is not checked: the descriptions mention the named pipe used for communication.
    words = ("plumbing", "piping", "sanitary", "duct", "rebar", "hvac")
    for tool in asyncio.run(server.list_tools()):
        text = (tool.description or "").lower()
        assert not any(word in text for word in words), tool.name


def test_config_note_appears_when_dry_run_is_required(
    tmp_path: pathlib.Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setenv("REVIT_SCRIPT_RUNNER_HOME", str(tmp_path))
    from script_runner_mcp import server as server_module

    assert server_module._config_note() == ""
    (tmp_path / "config.json").write_text(
        '{\n  // comment\n  "requireDryRunBeforeCommit": true\n}', encoding="utf-8"
    )
    note = server_module._config_note()
    assert "dry_run" in note
    assert len(server_module._RUN_SCRIPT_BASE + note) <= MAX_DESCRIPTION
