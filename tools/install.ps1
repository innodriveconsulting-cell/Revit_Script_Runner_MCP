<#
.SYNOPSIS
    Installs the built Revit Script Runner add-in for the current user. Copies files only; no downloads.
.DESCRIPTION
    Copies the build output to %APPDATA%\Autodesk\Revit\Addins\<RevitVersion>\ScriptRunner\ and the
    manifest to %APPDATA%\Autodesk\Revit\Addins\<RevitVersion>\ScriptRunner.addin.
    Refuses to run while Revit is open, because Revit locks loaded add-in DLLs.
.EXAMPLE
    .\tools\install.ps1 -WhatIf
    .\tools\install.ps1
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$RevitVersion = '2027',
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$targetFramework = 'net10.0-windows'
$source = Join-Path $repoRoot "src\ScriptRunner.Addin\bin\$Configuration\$targetFramework"
$addinsRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$destination = Join-Path $addinsRoot 'ScriptRunner'
$manifest = Join-Path $source 'ScriptRunner.addin'

if (-not (Test-Path (Join-Path $source 'ScriptRunner.Addin.dll'))) {
    throw "Build output not found in '$source'. Run: dotnet build ScriptRunner.slnx -c $Configuration"
}
if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    throw 'Revit is running. Close Revit before installing, because it locks loaded add-in files.'
}
if (-not (Test-Path $addinsRoot)) {
    throw "Revit $RevitVersion add-ins folder not found: '$addinsRoot'. Is Revit $RevitVersion installed for this user?"
}

if ($PSCmdlet.ShouldProcess($destination, 'Copy add-in files')) {
    # Replace the whole folder so files from an older version (for example removed DLLs) do not linger.
    if (Test-Path $destination) {
        Remove-Item -Path $destination -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    Get-ChildItem -Path $source | Where-Object { $_.Name -ne 'ScriptRunner.addin' } |
        Copy-Item -Destination $destination -Recurse -Force
}
if ($PSCmdlet.ShouldProcess((Join-Path $addinsRoot 'ScriptRunner.addin'), 'Copy manifest')) {
    Copy-Item -Path $manifest -Destination $addinsRoot -Force
}
Write-Output "Installed Revit Script Runner into '$addinsRoot'. Start Revit $RevitVersion to load it."
