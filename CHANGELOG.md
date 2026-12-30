# Changelog

All notable changes to this project are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [0.0.1] - 2026-12-30

First public release, for Revit 2027 on Windows.

### Included

- **Scripts in Revit:** run IronPython 3.4 scripts with the full Revit API, sent as text or read from
  an allowed folder.
- **Dry run and commit:** see every change before keeping it. `commit_dry_run` commits exactly what was
  checked. A failed commit leaves nothing behind.
- **Full results:** `OUT`, printed output, traceback with line numbers, warnings with element ids,
  dialogs, and described changes per category.
- **Undo:** undo the newest 1 to 10 runner commits through Revit's own Undo.
- **Dynamo compatibility:** `DocumentManager`, `TransactionManager`, `IN`, `OUT` and `UnwrapElement`.
- **Safety settings:** allowed script folders, blocked documents, required dry run, and limits for
  time, memory and changed elements.
- **Local and private:** a named pipe for the current Windows user with a token per session, and no
  outbound connections.
- **Run log:** every script, request and result is stored on the PC.
- **MCP server** with eight tools and a built-in guide for agents.

### Known limits

- Revit 2027 only.
- The add-in is not code-signed, so Revit asks before loading it the first time.
- No numpy, pandas or other compiled Python packages, and no Dynamo geometry or `.dyn` graphs.
- A single long Revit operation cannot be interrupted, and an endless loop around a bare `except:` may
  not be stoppable.
- Undo needs Revit to be left alone for a moment. It can time out while someone is working in Revit.

### Tested

- 139 core tests, 35 engine tests and 35 MCP server tests.
- In Revit 2027.4 on copies of real models, including a complete multi-stage modelling job driven by an
  AI agent. Those runs used the internal version 0.8.0. The code of 0.0.1 is the same apart from its
  version number, comments and test names.

[0.0.1]: https://github.com/innodriveconsulting-cell/Revit_Script_Runner_MCP/releases/tag/v0.0.1
