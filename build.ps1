# Builds the mod with the .NET 3.5 compiler in Windows, against the game's own assemblies.
# Two small parts need the mod itself: the one that talks with Move It, and the one that takes its name when it is off. So the mod is built
# twice, and the second one has both inside.
# It needs the files of Move It to build, from the Workshop or from the folder in -MoveIt. The mod itself does not need Move It.
# -ToShare builds it with the version for the Workshop, in bin\share\Content.
param([string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines', [string]$Workshop = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\255710', [string]$MoveIt, [switch]$ToShare)
$ErrorActionPreference = 'Stop'
# On the author's computer a copy lies beside the projects, also when this runs from the copy that workshop.ps1 makes.
if (-not $MoveIt) { $MoveIt = "$Workshop\1619685021", "$PSScriptRoot\..\CS1_OldMods\1619685021", "$PSScriptRoot\..\..\..\..\CS1_OldMods\1619685021" | Where-Object { Test-Path "$_\MoveIt.dll" } | Select-Object -First 1 }
if (-not $MoveIt) { throw 'Move It is needed to build. Subscribe to it, or give its folder with -MoveIt.' }
$managed = Join-Path $Game 'Cities_Data\Managed'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v3.5\csc.exe'
$refs = 'mscorlib', 'System', 'System.Core', 'System.Xml', 'UnityEngine', 'ICities', 'ColossalManaged', 'Assembly-CSharp', 'Assembly-CSharp-firstpass' |
    ForEach-Object { "/reference:$managed\$_.dll" }
$harmony = "/reference:$Workshop\2040656402\CitiesHarmony.Harmony.dll"
$links = "/reference:$MoveIt\MoveIt.dll", "/reference:$MoveIt\MoveItIntegration.dll"
$out = Join-Path $PSScriptRoot 'bin\CS1_Select'
if ($ToShare) { $out = Join-Path $PSScriptRoot 'bin\share\Content'; $refs = @($refs) + '/define:WORKSHOP' }
$part = Join-Path $PSScriptRoot 'bin\part'
New-Item -ItemType Directory -Force $out, $part | Out-Null
$common = '/nologo', '/noconfig', '/nostdlib', '/target:library', '/optimize+', '/warn:4'
& $csc $common $refs $harmony "/out:$part\CS1_Select.dll" "$PSScriptRoot\src\Select\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'The mod did not build.' }
& $csc $common $refs $links "/reference:$part\CS1_Select.dll" "/out:$part\MoveItLink.dll" "$PSScriptRoot\src\MoveItLink\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'The part for Move It did not build.' }
& $csc $common $refs "/reference:$part\CS1_Select.dll" "/out:$part\MoveIt.dll" "$PSScriptRoot\src\MoveIt\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'The part with the names of Move It did not build.' }
& $csc $common $refs $harmony "/resource:$part\MoveItLink.dll,MoveItLink.dll" "/resource:$part\MoveIt.dll,MoveIt.dll" "/out:$out\CS1_Select.dll" "$PSScriptRoot\src\Select\*.cs"
if ($LASTEXITCODE -ne 0) { throw 'The mod did not build with its parts.' }
Get-Item "$out\CS1_Select.dll" | Select-Object Name, Length
