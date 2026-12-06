param([switch]$Tests)
$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot -Parent
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$library=Join-Path $projectRoot 'vendor\MoonSharp\MoonSharp.Interpreter.dll'
if((Get-FileHash -LiteralPath $library -Algorithm SHA256).Hash -ne '1DB76110F21698639F55D28E21BDDB536C0C497CEB741DEE49FEDCCA9BCD1588'){throw 'MoonSharp checksum mismatch.'}
$kind=if($Tests){'tests'}else{'app'}
$output=Join-Path $projectRoot ('artifacts\'+$kind)
New-Item -ItemType Directory -Path $output -Force|Out-Null
$sources=@(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'src') -Recurse -Filter '*.cs' -File | Sort-Object FullName | ForEach-Object FullName)
$entry='LuaActions.BotEntry';$target='winexe';$defines='/define:RELEASE'
if($Tests){$sources+=@(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'tests\csharp') -Recurse -Filter '*.cs' -File|Sort-Object FullName|ForEach-Object FullName);$entry='LuaActions.TestEntry';$target='exe';$defines='/define:TESTS'}
$executable=Join-Path $output 'TibiaScape.Bot.exe'
& $compiler /nologo /optimize+ /platform:x64 "/target:$target" "/main:$entry" $defines "/out:$executable" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll "/reference:$library" $sources
if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
Copy-Item -LiteralPath $library -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'vendor\MoonSharp\LICENSE-MoonSharp.txt'),(Join-Path $projectRoot 'THIRD_PARTY_NOTICES.md') -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $projectRoot 'docs\RELEASE-README.md') -Destination (Join-Path $output 'README.md') -Force
foreach($folder in @('lib','scripts')){Copy-Item -LiteralPath (Join-Path $projectRoot $folder) -Destination $output -Recurse -Force}
foreach($file in @('ui-english.json','loot-sort-defaults.json')){Copy-Item -LiteralPath (Join-Path $projectRoot $file) -Destination $output -Force}
if($Tests){foreach($folder in @('tests','native-client-test','development')){Copy-Item -LiteralPath (Join-Path $projectRoot $folder) -Destination $output -Recurse -Force}}
Write-Output $executable
