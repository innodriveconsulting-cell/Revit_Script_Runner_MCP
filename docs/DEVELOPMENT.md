# Developing

## Requirements

- Windows, git, the .NET SDK 10.0.404 or a later 10.0 version, and Python 3.12 or later.
- Revit is only needed for tests inside Revit. The API reference files come from NuGet.

## Repository layout

| Path | Content |
|---|---|
| `src/ScriptRunner.Core` | Logic without Revit |
| `src/ScriptRunner.Python` | IronPython engine and Dynamo stand-in |
| `src/ScriptRunner.Addin` | Revit add-in and its manifest |
| `src/ScriptRunner.Mcp` | MCP server |
| `tests/addin` | xUnit tests for Core and the engine |
| `tests/mcp` | pytest tests for the MCP server |
| `tests/scripts` | Scripts for checking the add-in in a real Revit |
| `tools` | Install, uninstall and packaging scripts, and the dev host |
| `.github/workflows` | Automatic checks and releases |

Read [ARCHITECTURE.md](ARCHITECTURE.md) first. The most important rule: only code called from the
ExternalEvent handler or from Revit's own events may use the Revit API.

## Build and test the add-in

```powershell
dotnet build ScriptRunner.slnx -c Release
dotnet test ScriptRunner.slnx -c Release --no-build
dotnet format ScriptRunner.slnx --verify-no-changes
```

Warnings are treated as errors.

## Test the MCP server

```powershell
cd src\ScriptRunner.Mcp
python -m venv .venv
.venv\Scripts\python -m pip install --require-hashes -r requirements-dev.txt
.venv\Scripts\python -m pip install --no-deps -e .
.venv\Scripts\python -m ruff check src ..\..\tests\mcp
.venv\Scripts\python -m ruff format --check src ..\..\tests\mcp
.venv\Scripts\python -m mypy
.venv\Scripts\python -m pytest
```

Build the solution in `Release` first. Some tests start the dev host, a small program with the real
listener and Python engine but no Revit. They are skipped when it has not been built.

To check existing scripts against the script check, set `SCRIPT_RUNNER_SAMPLE_SCRIPTS` to a folder of
`.py` files before running the C# tests.

## Test in Revit

Automatic tests cannot cover the Revit API. After changing `ScriptRunner.Addin`:

1. Close Revit, build in `Release`, and run `tools\install.ps1`.
2. Open a **copy** of a model.
3. Run the scripts from [tests/scripts](../tests/scripts/README.md), which lists the expected result
   of each.
4. Close Revit without saving.

## Dependencies

Versions are pinned. Python packages are locked with hashes. After editing a `requirements*.in` file:

```powershell
.venv\Scripts\python -m piptools compile --generate-hashes -o requirements.txt requirements.in
.venv\Scripts\python -m piptools compile --generate-hashes -o requirements-dev.txt requirements-dev.in
```

## Supporting another Revit version

`src/ScriptRunner.Addin/ScriptRunner.Addin.csproj` selects the target framework and Revit API package
by the property `RevitVersion`. To add a version, add a property group for it, and check
`ScriptRunner.Core`, `ScriptRunner.Python`, `install.ps1` and `package.ps1`, which currently assume
`net10.0-windows`. Then repeat the tests in that Revit.

## Making a release

1. Set the new version in `Directory.Build.props`, `src/ScriptRunner.Mcp/pyproject.toml` and
   `src/ScriptRunner.Mcp/src/script_runner_mcp/__init__.py`.
2. If the message format changed, raise the protocol number in `RunnerInfo.cs` and `__init__.py`.
3. Add a section `## [<version>]` to `CHANGELOG.md`. It becomes the release text.
4. Test in Revit.
5. Merge to `main`, then create and push the tag:

   ```powershell
   git tag -a v0.0.2 -m "Revit Script Runner 0.0.2"
   git push origin v0.0.2
   ```

The release workflow then checks the version, runs all tests, builds the zip with
`tools\package.ps1` and publishes the GitHub release. To build the zip on your own PC:

```powershell
.\tools\package.ps1
```

## Contributing

Open an issue before starting larger work. Keep one topic per pull request, add tests, update the
documentation, and use [Conventional Commits](https://www.conventionalcommits.org/) for commit
messages. Contributions are accepted under the project's Apache 2.0 licence. Never include Revit
models, run logs or other project data.
