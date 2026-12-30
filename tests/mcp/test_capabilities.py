"""The guide must be reachable however the client works."""

from __future__ import annotations

import asyncio

from mcp.client.client import Client

from script_runner_mcp.guide import GUIDE
from script_runner_mcp.server import server


async def _handshake() -> tuple[object, list[str], list[str], str]:
    async with Client(server) as client:
        capabilities = client.server_capabilities
        resources = [r.name for r in (await client.list_resources()).resources]
        prompts = [p.name for p in (await client.list_prompts()).prompts]
        result = await client.call_tool("get_guide", {})
        text = "".join(getattr(block, "text", "") for block in result.content)
        return capabilities, resources, prompts, text


def test_initialize_advertises_prompts_resources_and_the_guide_tool() -> None:
    capabilities, resources, prompts, text = asyncio.run(_handshake())
    assert getattr(capabilities, "prompts", None) is not None
    assert getattr(capabilities, "resources", None) is not None
    assert "script_runner_guide" in resources
    assert "script_runner_guide" in prompts
    assert text == GUIDE
