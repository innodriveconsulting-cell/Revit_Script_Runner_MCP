<#
.SYNOPSIS
    Builds the release zip: the compiled add-in, the MCP server, install scripts and documentation.
.DESCRIPTION
    Writes artifacts\RevitScriptRunner-<version>.zip and a .sha256 file next to it. Files keep their
    repository paths, so tools\install.ps1 works the same from the zip and from a clone.
.EXAMPLE
    .\tools\package.ps1
    .\tools\package.ps1 -SkipBuild
#>
[CmdletBinding()]
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
[xml]$props = Get-Content -Raw (Join-Path $repoRoot 'Directory.Build.props')
$version = ([string]$props.Project.PropertyGroup.Version).Trim()
$name = "RevitScriptRunner-$version"
$artifacts = Join-Path $repoRoot 'artifacts'
$stage = Join-Path $artifacts $name
$binary = 'src\ScriptRunner.Addin\bin\Release\net10.0-windows'

if (-not $SkipBuild) {
    dotnet build (Join-Path $repoRoot 'ScriptRunner.slnx') -c Release
    if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
}
$addin = Join-Path $repoRoot "$binary\ScriptRunner.Addin.dll"
if (-not (Test-Path $addin)) { throw "Build output not found: $addin" }
$built = (Get-Item $addin).VersionInfo.ProductVersion
if ($built -ne $version -and -not $built.StartsWith("$version+")) {
    throw "The build output is version $built, not $version. Build in Release first."
}

if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path (Join-Path $stage $binary) | Out-Null

# Compiled add-in, without debug symbols and XML documentation.
Get-ChildItem (Join-Path $repoRoot $binary) |
    Where-Object { $_.Extension -ne '.pdb' -and $_.Name -notlike 'ScriptRunner.*.xml' } |
    Copy-Item -Destination (Join-Path $stage $binary) -Recurse -Force
if (Get-ChildItem $stage -Recurse -Filter 'RevitAPI*.dll') { throw 'The Revit API must not be packaged.' }

# Everything else comes from git, so local files such as .venv or logs cannot slip in.
$include = @(
    'src/ScriptRunner.Mcp', 'tools/install.ps1', 'tools/uninstall.ps1', 'docs', 'licenses',
    'README.md', 'CHANGELOG.md', 'SECURITY.md', 'LICENSE', 'NOTICE', 'THIRD-PARTY-NOTICES.md'
)
$files = git -C $repoRoot ls-files -- $include
if ($LASTEXITCODE -ne 0 -or -not $files) { throw 'git ls-files failed.' }
foreach ($file in $files) {
    $target = Join-Path $stage $file
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item (Join-Path $repoRoot $file) $target
}

$zip = Join-Path $artifacts "$name.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path "$zip.sha256" -Value "$hash  $name.zip" -Encoding ascii
Remove-Item -Recurse -Force $stage
Write-Output "Created $zip"
Write-Output "SHA-256 $hash"
