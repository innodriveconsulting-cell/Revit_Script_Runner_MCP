<#
.SYNOPSIS
    Removes the Revit Script Runner add-in for the current user.
.DESCRIPTION
    Deletes %APPDATA%\Autodesk\Revit\Addins\<RevitVersion>\ScriptRunner.addin and the ScriptRunner folder.
    Run logs, sessions and config under %LOCALAPPDATA%\RevitScriptRunner are kept unless -RemoveData is given.
.EXAMPLE
    .\tools\uninstall.ps1 -WhatIf
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$RevitVersion = '2027',
    [switch]$RemoveData
)

$ErrorActionPreference = 'Stop'
$addinsRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$manifest = Join-Path $addinsRoot 'ScriptRunner.addin'
$folder = Join-Path $addinsRoot 'ScriptRunner'
$data = Join-Path $env:LOCALAPPDATA 'RevitScriptRunner'

if (Get-Process -Name 'Revit' -ErrorAction SilentlyContinue) {
    throw 'Revit is running. Close Revit before uninstalling, because it locks loaded add-in files.'
}
if ((Test-Path $manifest) -and $PSCmdlet.ShouldProcess($manifest, 'Delete manifest')) {
    Remove-Item -Path $manifest -Force
}
if ((Test-Path $folder) -and $PSCmdlet.ShouldProcess($folder, 'Delete add-in folder')) {
    Remove-Item -Path $folder -Recurse -Force
}
if ($RemoveData -and (Test-Path $data) -and $PSCmdlet.ShouldProcess($data, 'Delete run logs, sessions and config')) {
    Remove-Item -Path $data -Recurse -Force
}
Write-Output "Revit Script Runner removed from '$addinsRoot'."
