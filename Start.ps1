param([string]$Profile='default')
$ErrorActionPreference='Stop'
if($Profile -notmatch '^[A-Za-z0-9_-]{1,48}$'){throw 'Invalid profile name.'}
& (Join-Path $PSScriptRoot 'Build.ps1')
if($LASTEXITCODE -ne 0){throw 'Build failed.'}
$executable=Join-Path $PSScriptRoot 'artifacts\app\TibiaScape.Bot.exe'
$dataRoot=Join-Path $PSScriptRoot '.local\workspaces'
Start-Process -FilePath $executable -ArgumentList @('--data-root',('"'+$dataRoot+'"'),'--profile',$Profile) -WorkingDirectory (Split-Path $executable) -WindowStyle Normal
