# Runs the mod in a small city in the Unity 5.6.7 editor, without the game. The city runs on the game's own code, and its interface,
# roads, houses and cars are read from the game's files. The tests have a mouse of their own and save pictures in
# bin\bench-<test>-<screen>\Out.
# Each test and screen has its own project, so several run at the same time. Everything from the game stays in bin.
param([string]$Tests = 'select move copy join arrange file objects elsewhere', [string]$Screens = '3840x1933 1920x1080', [string]$Unity = 'C:\Program Files\Unity\Editor\Unity.exe',
    [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Cities_Skylines', [int]$AtOnce = 8,
    [string]$MoveIt = "$PSScriptRoot\..\..\..\CS1_OldMods\1619685021",
    [string]$Objects = "$PSScriptRoot\..\..\..\CS1_ProceduralObjects\bin\CS1_ProceduralObjects\CS1_ProceduralObjects.dll",
    [string]$Harmony = 'C:\Program Files (x86)\Steam\steamapps\workshop\content\255710\2040656402')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..").Path
$managed = "$Game\Cities_Data\Managed"
$code = "$root\bin\bench-code"
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v3.5\csc.exe'
New-Item -ItemType Directory -Force $code | Out-Null

# The copy of the game's code is only made again after a change. A new file makes Unity import it again.
$made = Get-Item "$code\CitiesGame.dll" -ErrorAction SilentlyContinue
if (-not $made -or (Get-Item "$PSScriptRoot\Patch.cs", "$managed\Assembly-CSharp.dll" | Where-Object { $_.LastWriteTime -gt $made.LastWriteTime })) {
    Copy-Item (Join-Path (Split-Path $Unity) 'Data\Managed\Mono.Cecil.dll') $code -Force
    & $csc /nologo /warn:4 "/reference:$code\Mono.Cecil.dll" "/out:$code\Patch.exe" "$PSScriptRoot\Patch.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Patch.cs did not build.' }
    & "$code\Patch.exe" $managed $code
    if ($LASTEXITCODE -ne 0) { throw 'The game''s code could not be copied.' }
    Copy-Item "$managed\ICities.dll", "$managed\ICSharpCode.SharpZipLib.dll", "$managed\PopsApiWrapper.dll" $code -Force
}
# Move It, so that its own undo and copying can be tried. It stays in bin too.
$parts = 'MoveIt.dll', 'MoveItIntegration.dll', 'UnifiedUILib.dll', 'EManagersLib.API.dll'
foreach ($part in $parts) {
    if (Test-Path "$code\$part") { continue }
    & "$code\Patch.exe" $managed $code (Join-Path $MoveIt $part)
    if ($LASTEXITCODE -ne 0) { throw "$part could not be copied." }
}
# Our own mod Procedural Objects, as it is built now, for the test of its objects. It is only read there.
$copy = Get-Item "$code\CS1_ProceduralObjects.dll" -ErrorAction SilentlyContinue
if (-not $copy -or (Get-Item $Objects).LastWriteTime -gt $copy.LastWriteTime) {
    & "$code\Patch.exe" $managed $code $Objects
    if ($LASTEXITCODE -ne 0) { throw 'Procedural Objects could not be copied.' }
}
Copy-Item "$Harmony\CitiesHarmony.Harmony.dll" $code -Force
$libraries = @('CitiesGame.dll', 'CitiesGame-firstpass.dll', 'ColossalManaged.dll', 'ICities.dll', 'ICSharpCode.SharpZipLib.dll', 'PopsApiWrapper.dll') + $parts + 'CS1_ProceduralObjects.dll' + 'CitiesHarmony.Harmony.dll'
$bench = Get-ChildItem "$PSScriptRoot\*.cs" -Exclude Patch.cs

(Get-Content "$root\src\MoveItLink\Link.cs") -notmatch '^\[assembly:' | Set-Content "$code\Link.cs" -Encoding utf8
# A mistake in the code is found here in a second, and not after Unity has started.
$references = @($libraries | ForEach-Object { "/reference:$code\$_" }) + "/reference:$(Join-Path (Split-Path $Unity) 'Data\Managed\UnityEngine.dll')" + "/reference:$(Join-Path (Split-Path $Unity) 'Data\Managed\UnityEditor.dll')"
& $csc /nologo /target:library /define:UNITY_EDITOR /nowarn:1701,0649,0169 $references "/out:$code\Check.dll" (Get-ChildItem "$root\src\Select\*.cs").FullName "$code\Link.cs" $bench.FullName
if ($LASTEXITCODE -ne 0) { throw 'The test did not build.' }

$started = New-Object Collections.ArrayList
function Wait-Until([scriptblock]$Done) {
    while (-not (& $Done)) {
        foreach ($r in $started) { if (-not $r.Process.HasExited -and ((Get-Date) - $r.Since).TotalSeconds -gt 110) { $r.Process.Kill(); $r.Late = $true } }
        Start-Sleep -Milliseconds 200
    }
}

$runs = foreach ($test in $Tests -split ' ') { foreach ($screen in $Screens -split ' ') {
    $project = "$root\bin\bench-$test-$screen"
    New-Item -ItemType Directory -Force "$project\Assets\Mod", "$project\Assets\Bench", "$project\Assets\Plugins", "$project\Assets\Fonts", "$project\Files\Locale", "$project\Out" | Out-Null
    if (-not (Test-Path "$project\Assets\Fonts\OpenSans.ttf")) {
        python "$PSScriptRoot\fonts.py" $Game "$project\Assets\Fonts"
        if ($LASTEXITCODE -ne 0) { throw 'The game''s fonts were not found.' }
    }
    Copy-Item ($libraries | ForEach-Object { "$code\$_" }) "$project\Assets\Plugins" -Force
    Copy-Item "$Game\Files\Locale\en.locale" "$project\Files\Locale" -Force
    Copy-Item "$root\src\Select\*.cs" "$project\Assets\Mod" -Force
    # It is a file of its own in the finished mod, and here everything is one.
    (Get-Content "$root\src\MoveItLink\Link.cs") -notmatch '^\[assembly:' | Set-Content "$project\Assets\Mod\Link.cs" -Encoding utf8

    Copy-Item ($bench.FullName + (Get-ChildItem "$PSScriptRoot\*.shader").FullName) "$project\Assets\Bench" -Force
    Set-Content "$project\setup.txt" $screen, $Game, $test -Encoding utf8
    # The game's own settings from the last run, kept in the project. The test starts as a new player.
    Remove-Item "$project\test.txt", "$project\Out\*.png", "$project\Data" -Recurse -ErrorAction SilentlyContinue
    # With more of them they all get so slow that some run out of time.
    Wait-Until { @($started | Where-Object { -not $_.Process.HasExited }).Count -lt $AtOnce }
    $process = Start-Process $Unity -ArgumentList "-batchmode -projectPath `"$project`" -executeMethod Bench.BenchTest.Run -logFile `"$project\test.log`"" -PassThru
    # Windows only remembers how it ended for those who hold on to it.
    $null = $process.Handle
    $run = [pscustomobject]@{ Name = "$test $screen"; Project = $project; Process = $process; Since = Get-Date; Late = $false }
    $null = $started.Add($run)
    $run
} }
$bad = 0
foreach ($run in $runs) {
    Wait-Until { $run.Process.HasExited }
    if ($run.Late) { Write-Output "$($run.Name): Unity took too long and was stopped."; $bad++; continue }
    if (-not (Test-Path "$($run.Project)\test.txt")) {
        Write-Output "$($run.Name): no result, see $($run.Project)\test.log"
        Select-String -Path "$($run.Project)\test.log" -Pattern 'error CS' | ForEach-Object { $_.Line } | Select-Object -Unique
        $bad++; continue
    }
    Write-Output "== $($run.Name)"
    Get-Content "$($run.Project)\test.txt" -Encoding utf8
    if ($run.Process.ExitCode -ne 0) { $bad++ }
}

exit $bad
