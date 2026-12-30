"""Send one JSON-RPC request to a Revit session over its named pipe."""

from __future__ import annotations

import asyncio
import json
import time
import uuid
from collections.abc import Callable
from typing import Any, Protocol

from . import PROTOCOL_VERSION
from .session_discovery import Session

MAX_RESPONSE_BYTES = 64 * 1024 * 1024
_ERROR_PIPE_BUSY = 231


class RunnerError(Exception):
    """The add-in returned an error, or the pipe could not be used."""

    def __init__(self, message: str, code: int | None = None) -> None:
        """Create the error with an optional JSON-RPC code."""
        super().__init__(message)
        self.code = code


class Stream(Protocol):
    """The subset of a binary file object the client needs."""

    def write(self, data: bytes, /) -> int | None:
        """Write bytes."""

    def read(self, size: int = -1, /) -> bytes | None:
        """Read up to size bytes."""

    def close(self) -> None:
        """Close the stream."""


def _open_pipe(path: str) -> Stream:
    # A named pipe opens like a file on Windows. Retry briefly while all instances are busy.
    deadline = time.monotonic() + 5.0
    while True:
        try:
            return open(path, "r+b", buffering=0)  # noqa: SIM115 - closed by the caller
        except OSError as error:
            if getattr(error, "winerror", None) == _ERROR_PIPE_BUSY and time.monotonic() < deadline:
                time.sleep(0.05)
                continue
            raise


def call(
    session: Session,
    method: str,
    params: dict[str, Any] | None = None,
    opener: Callable[[str], Stream] = _open_pipe,
) -> Any:
    """Call a method and return its result, or raise RunnerError."""
    if session.protocol_version != PROTOCOL_VERSION:
        raise RunnerError(
            f"Revit pid {session.pid} runs Script Runner {session.runner_version} with protocol "
            f"{session.protocol_version}, but this MCP server speaks protocol {PROTOCOL_VERSION}. "
            "Install matching versions of the add-in and the MCP server."
        )
    request_id = str(uuid.uuid4())
    payload = {
        "jsonrpc": "2.0",
        "id": request_id,
        "method": method,
        "params": {**(params or {}), "auth": session.token},
    }
    try:
        stream = opener(session.pipe)
    except FileNotFoundError as error:
        raise RunnerError(
            f"The pipe for Revit pid {session.pid} does not exist; Revit may have closed or the "
            "listener was stopped. Call list_revit_sessions."
        ) from error
    except PermissionError as error:
        raise RunnerError(
            f"Access to the pipe of Revit pid {session.pid} was denied; it belongs to another "
            "Windows user."
        ) from error
    try:
        stream.write(json.dumps(payload).encode("utf-8") + b"\n")
        line = _read_line(stream)
    finally:
        stream.close()

    response = json.loads(line)
    if response.get("id") != request_id:
        raise RunnerError("The add-in answered a different request id; protocol error.")
    if "error" in response:
        failure = response["error"]
        raise RunnerError(str(failure.get("message")), int(failure.get("code", 0)))
    return response.get("result")


def _read_line(stream: Stream) -> bytes:
    buffer = bytearray()
    while True:
        chunk = stream.read(65536)
        if not chunk:
            raise RunnerError("The add-in closed the connection before answering.")
        newline = chunk.find(b"\n")
        if newline >= 0:
            buffer += chunk[:newline]
            return bytes(buffer)
        buffer += chunk
        if len(buffer) > MAX_RESPONSE_BYTES:
            raise RunnerError("The add-in's response exceeded 64 MB.")


async def call_async(
    session: Session,
    method: str,
    params: dict[str, Any] | None = None,
    timeout_s: float = 60.0,
) -> Any:
    """Run call() on a worker thread with a timeout."""
    try:
        return await asyncio.wait_for(
            asyncio.to_thread(call, session, method, params), timeout=timeout_s
        )
    except TimeoutError as error:
        raise RunnerError(
            f"No answer from Revit pid {session.pid} within {timeout_s:g} s. Revit may be busy; "
            "call ping to check its state."
        ) from error
