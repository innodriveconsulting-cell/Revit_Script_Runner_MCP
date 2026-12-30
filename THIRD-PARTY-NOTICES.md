# Third-party notices

Revit Script Runner is licensed under the [Apache License 2.0](LICENSE). It uses the components below,
which keep their own licences.

## Included in the release zip

| Component | Version | Licence |
|---|---|---|
| [IronPython](https://github.com/IronLanguages/ironpython3) | 3.4.2 | Apache-2.0 |
| [IronPython standard library](https://github.com/IronLanguages/ironpython3) | 3.4.2 | Python Software Foundation License and others, see [licenses/IronPython.StdLib.License.txt](licenses/IronPython.StdLib.License.txt) |
| [Dynamic Language Runtime](https://github.com/IronLanguages/dlr) | as required by IronPython | Apache-2.0 |
| [Mono.Unix](https://github.com/mono/mono.posix) | as required by IronPython | MIT |
| [System.CodeDom](https://github.com/dotnet/runtime) | as required by IronPython | MIT |

### MIT License (Mono.Unix, System.CodeDom)

Mono.Unix: Copyright (c) .NET Foundation and Contributors, and the Mono project contributors.
System.CodeDom: Copyright (c) .NET Foundation and Contributors.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT
LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN
NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Downloaded during setup or build, not included

- The MCP server installs its Python packages from PyPI. They are listed in
  `src/ScriptRunner.Mcp/requirements.txt`.
- The build uses the `Nice3point.Revit.Api` packages from NuGet as compile-time references to the Revit
  API. The Revit API itself belongs to Autodesk, comes with Revit, and is not part of this project's
  downloads.
- The tests use xUnit, pytest, ruff and mypy.
