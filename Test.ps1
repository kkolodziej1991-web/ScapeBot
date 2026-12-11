param([ValidateSet('All','Input','UI','Performance','Profiling','Project','Focus','Background','Insights','Packing','Trade')][string]$Mode='All')
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Build.ps1') -Tests
if($LASTEXITCODE -ne 0){throw 'Test build failed.'}
& (Join-Path $PSScriptRoot 'artifacts\tests\TibiaScape.Bot.exe') $Mode
if($LASTEXITCODE -ne 0){throw "Tests failed: $Mode"}
