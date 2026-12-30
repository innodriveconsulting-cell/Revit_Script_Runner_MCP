"""Tests for the JSON-RPC pipe client, using an in-memory stream."""

from __future__ import annotations

import json
from dataclasses import replace
from typing import Any

import pytest

from script_runner_mcp.pipe_client import RunnerError, call
from script_runner_mcp.session_discovery import Session


class FakePipe:
    """Records what the client writes and answers with a scripted response."""

    def __init__(self, respond: Any) -> None:
        self.sent: dict[str, Any] = {}
        self._respond = respond
        self._out = b""
        self.closed = False

    def write(self, data: bytes, /) -> int:
        self.sent = json.loads(data.decode("utf-8"))
        self._out = self._respond(self.sent)
        return len(data)

    def read(self, size: int = -1, /) -> bytes:
        chunk, self._out = self._out[:size], self._out[size:]
        return chunk

    def close(self) -> None:
        self.closed = True


def answer(result: Any) -> Any:
    return lambda req: (
        json.dumps({"jsonrpc": "2.0", "id": req["id"], "result": result}).encode() + b"\n"
    )


def test_sends_token_and_returns_result(session: Session) -> None:
    pipe = FakePipe(answer({"state": "idle"}))
    assert call(session, "ping", opener=lambda path: pipe) == {"state": "idle"}
    assert pipe.sent["params"]["auth"] == "token-1234"
    assert pipe.sent["method"] == "ping"
    assert pipe.closed


def test_error_response_raises_with_code(session: Session) -> None:
    def respond(req: dict[str, Any]) -> bytes:
        body = {
            "jsonrpc": "2.0",
            "id": req["id"],
            "error": {"code": -32001, "message": "Unauthorized"},
        }
        return json.dumps(body).encode() + b"\n"

    with pytest.raises(RunnerError, match="Unauthorized") as caught:
        call(session, "ping", opener=lambda path: FakePipe(respond))
    assert caught.value.code == -32001


def test_mismatched_id_is_rejected(session: Session) -> None:
    pipe = FakePipe(lambda req: b'{"jsonrpc":"2.0","id":"other","result":1}\n')
    with pytest.raises(RunnerError, match="different request id"):
        call(session, "ping", opener=lambda path: pipe)


def test_protocol_mismatch_stops_before_connecting(session: Session) -> None:
    def never(path: str) -> FakePipe:
        raise AssertionError("should not connect")

    with pytest.raises(RunnerError, match="protocol 99"):
        call(replace(session, protocol_version=99), "ping", opener=never)


def test_missing_pipe_gives_actionable_error(session: Session) -> None:
    def missing(path: str) -> FakePipe:
        raise FileNotFoundError(path)

    with pytest.raises(RunnerError, match="list_revit_sessions"):
        call(session, "ping", opener=missing)


def test_connection_closed_without_answer(session: Session) -> None:
    with pytest.raises(RunnerError, match="closed the connection"):
        call(session, "ping", opener=lambda path: FakePipe(lambda req: b""))
