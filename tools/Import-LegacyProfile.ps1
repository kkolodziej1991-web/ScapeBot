param([Parameter(Mandatory=$true)][string]$Source,[string]$Profile='default')
$ErrorActionPreference='Stop'
if($Profile -notmatch '^[A-Za-z0-9_-]{1,48}$'){throw 'Invalid profile name.'}
$projectRoot=Split-Path $PSScriptRoot -Parent
$sourceRoot=(Resolve-Path -LiteralPath $Source).Path
$destination=Join-Path $projectRoot ('.local\workspaces\'+$Profile)
if(Test-Path -LiteralPath (Join-Path $destination 'last-session.json')){throw 'Destination already has a session; choose a different profile name.'}
New-Item -ItemType Directory -Path $destination -Force|Out-Null
$names=@('last-session.json','loot-settings.json','loot-sort-rules.json','gameplay-tools-settings.json','skilling-settings.json','loot-alert.json','greeted-players.json','route-planner.json','loot-sets.json','sorting-characters.json','sorting-categories.json')
foreach($name in $names){$sourceFile=Join-Path $sourceRoot $name;if(Test-Path -LiteralPath $sourceFile){Copy-Item -LiteralPath $sourceFile -Destination $destination}}
$routeSource=Join-Path $sourceRoot 'scripts'
if(Test-Path -LiteralPath $routeSource){Copy-Item -LiteralPath $routeSource -Destination $destination -Recurse}
$sessionPath=Join-Path $destination 'last-session.json'
if(Test-Path -LiteralPath $sessionPath){
    $session=Get-Content -LiteralPath $sessionPath -Raw|ConvertFrom-Json
    $prefix=$sourceRoot.TrimEnd('\')+'\'
    if($session.File -and $session.File.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){$session.File=Join-Path $destination $session.File.Substring($prefix.Length)}
    [IO.File]::WriteAllText($sessionPath,($session|ConvertTo-Json -Depth 20),[Text.UTF8Encoding]::new($false))
}
Write-Output "Imported local settings and routes to $destination. This directory is excluded from Git."
