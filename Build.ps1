param([switch]$Tests)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'tools\Build.ps1') -Tests:$Tests
