# Builds and tests, then copies the mod to the game's local mods folder. Close the game first.
$ErrorActionPreference = 'Stop'
function Assert-Closed { if (Get-Process Cities -ErrorAction SilentlyContinue) { throw 'Close Cities: Skylines first. Nothing was installed.' } }
Assert-Closed
& "$PSScriptRoot\build.ps1"
& powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\test.ps1"
if ($LASTEXITCODE -ne 0) { throw 'The tests failed. Nothing was installed.' }
$source = Join-Path $PSScriptRoot 'bin\CS1_Select\CS1_Select.dll'
$target = Join-Path $env:LOCALAPPDATA 'Colossal Order\Cities_Skylines\Addons\Mods\CS1_Select\CS1_Select.dll'
# The game may have been started since. It loads a mod again when its file changes.
Assert-Closed
New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
Copy-Item $source $target -Force
if ((Get-FileHash $source).Hash -ne (Get-FileHash $target).Hash) { throw "$target differs from the build." }
Write-Output "INSTALLED $target"
