# Runs the checks that need no running game: first the mod's own logic, then the finished mod against the game's own code. Run build.ps1 first.
# bin\old-colors.bin can hold what Prop Painter has saved in a real city. It is not kept in git.
# Move It is no longer subscribed. A copy of it lies beside the projects.
param([string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines', [string]$Workshop = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\255710', [string]$MoveIt = "$PSScriptRoot\..\CS1_OldMods\1619685021")
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v3.5\csc.exe'
$bin = Join-Path $PSScriptRoot 'bin'
# These files must stay free of Unity and the game.
$pure = 'Shade', 'Store', 'SavedColors', 'Steps', 'Settings', 'Text', 'Motion', 'Arrange', 'Kind', 'Saved' | ForEach-Object { "$PSScriptRoot\src\Select\$_.cs" }
& $csc /nologo /optimize+ /warn:4 "/out:$bin\Tests.exe" $pure "$PSScriptRoot\tests\Tests.cs"
if ($LASTEXITCODE -ne 0) { throw 'The tests did not build.' }
& "$bin\Tests.exe" "$bin\old-colors.bin"
if ($LASTEXITCODE -ne 0) { exit 1 }
$managed = "$Game\Cities_Data\Managed"
New-Item -ItemType Directory -Force "$bin\code" | Out-Null
$refs = "$managed\Assembly-CSharp.dll", "$managed\UnityEngine.dll", "$managed\ICities.dll", "$managed\ColossalManaged.dll", "$Workshop\2040656402\CitiesHarmony.Harmony.dll", "$bin\CS1_Select\CS1_Select.dll" | ForEach-Object { "/reference:$_" }
& $csc /nologo /warn:4 /nowarn:1701 $refs "/out:$bin\code\CodeTest.exe" "$PSScriptRoot\tests\code\CodeTest.cs"
if ($LASTEXITCODE -ne 0) { throw 'The test of the code did not build.' }
& "$bin\code\CodeTest.exe" "$bin\CS1_Select" $managed "$Workshop\2040656402" $MoveIt
exit $LASTEXITCODE
