# Can a small file with Move It's name take its place, so the player's other mods work unchanged? Runs in the Mono of the Unity 5.6.7 editor
# with the game's own libraries and the mods from the Workshop, not in the game. Changes nothing outside bin.
#   names.ps1                   tries the stand-in here
#   names.ps1 -Ours <folder>    tries a finished mod. The folder is bin\part
#   names.ps1 -Mod <CS1_Select.dll>    also lets the finished mod find the ones that want to be asked when something is copied
param([string]$Ours = '', [string]$Mod = '', [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines', [string]$Workshop = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\255710',
    [string]$Mono = 'C:\Program Files\Unity\Editor\Data\Mono\bin\mono.exe')
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v3.5\csc.exe'
$managed = "$Game\Cities_Data\Managed"
$bin = Join-Path $PSScriptRoot '..\..\bin\names'
New-Item -ItemType Directory -Force $bin | Out-Null
$bin = (Resolve-Path $bin).Path
& $csc /nologo "/out:$bin\Names.exe" "$PSScriptRoot\Names.cs"
if ($LASTEXITCODE -ne 0) { throw 'The test did not build.' }
$refs = 'mscorlib', 'System', 'System.Core', 'UnityEngine', 'ColossalManaged', 'Assembly-CSharp' | ForEach-Object { "/reference:$managed\$_.dll" }
$common = '/nologo', '/noconfig', '/nostdlib', '/target:library'
function Build($name, $define) {
    New-Item -ItemType Directory -Force "$bin\$name" | Out-Null
    & $csc $common $refs "/define:$define" "/out:$bin\$name\MoveIt.dll" "$PSScriptRoot\StandIn.cs"
    if ($LASTEXITCODE -ne 0) { throw 'The stand-in did not build.' }
}
Build 'ours' 'WHOLE'; Build 'no-selection' 'NO_SELECTION'; Build 'no-state' 'NO_STATE'
if (-not $Ours) { $Ours = "$bin\ours" }
$env:MONO_PATH = $managed
# Harmony and the mods that talk with Move It, in the order of their numbers.
$mods = '1637663252', '2040656402', '2133705267', '2133885971', '2140418403', '2472062376', '2511258910', '2778750497', '2879388328', '2956854293', '2960858317' |
    ForEach-Object { "$Workshop\$_" } | Where-Object { Test-Path $_ }
$old = (Resolve-Path "$PSScriptRoot\..\..\..\CS1_OldMods\1619685021").Path
$bad = $false
function Try-Names($title, $fail, $folders) {
    $title
    & $Mono "$bin\Names.exe" $managed $folders
    if (($LASTEXITCODE -ne 0) -ne $fail) { $script:bad = $true; '  NOT AS EXPECTED' }
    ''
}
Try-Names '1. The real Move It alone. This is how it is today' $false (@($old) + $mods)
Try-Names '2. Ours alone, Move It is gone' $false (@($Ours) + $mods)
Try-Names '3. Ours, and Move It is still subscribed. Move It wins, because it is loaded after ours' $false (@($Ours, $old) + $mods)
Try-Names '4. The same, but ours is loaded after all the others' $false (@($old) + $mods + "+$Ours")
# Only Prop Control and Tree Control use these names. Without them there is nothing that can fail.
if ($mods -match '2956854293|2960858317') {
    Try-Names '5. A stand-in without the selection. This one has to fail' $true (@("$bin\no-selection") + $mods)
    Try-Names '6. A stand-in without the state of the tool. This one has to fail' $true (@("$bin\no-state") + $mods)
}
else { '5 and 6 are left out. They have to fail on Prop Control and Tree Control, and those are not subscribed.'; '' }
if ($Mod) { Try-Names '7. The finished mod finds the ones to ask, with the real Move It' $false (@($old) + $mods + "=$Mod"); Try-Names '8. The same without Move It' $false (@($Ours) + $mods + "=$Mod") }
if ($bad) { exit 1 }
'Everything went as expected.'
