<#
  Builds ValheimChatFixer.dll (and the offline tests) with the Roslyn compiler from Visual Studio / Build Tools.
  No .NET SDK and no NuGet download needed: it compiles against the DLLs of your own Valheim install.

  Usage:
    powershell -ExecutionPolicy Bypass -File build.ps1                       # build mod + tests, run tests
    powershell -ExecutionPolicy Bypass -File build.ps1 -SkipTests
    powershell -ExecutionPolicy Bypass -File build.ps1 -ValheimDir "E:\Games\Valheim"
#>
param(
    [string]$ValheimDir = "D:\Steam\steamapps\common\Valheim",
    [string]$Csc = "",
    [switch]$SkipTests
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$local = Join-Path (Split-Path $root) "_local"   # build output, kept out of the mod folder and out of git

if (-not $Csc) {
    $candidates = @()
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $candidates += & $vswhere -products * -latest -find "MSBuild\**\Bin\Roslyn\csc.exe" 2>$null
    }
    $candidates += Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio", "$env:ProgramFiles\Microsoft Visual Studio" `
        -Recurse -Filter csc.exe -ErrorAction SilentlyContinue | Where-Object { $_.FullName -like "*\Roslyn\csc.exe" } | ForEach-Object { $_.FullName }
    $Csc = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Csc) { throw "Roslyn csc.exe not found. Install 'Visual Studio Build Tools' (C# compiler) or pass -Csc <path>." }
Write-Host "Compiler: $Csc"

$managed = Join-Path $ValheimDir "valheim_Data\Managed"
$core = Join-Path $ValheimDir "BepInEx\core"
foreach ($p in @($managed, $core)) { if (-not (Test-Path $p)) { throw "Not found: $p (is BepInEx installed? pass -ValheimDir)" } }

$refs = @(
    "$managed\mscorlib.dll", "$managed\System.dll", "$managed\System.Core.dll", "$managed\netstandard.dll",
    "$managed\assembly_valheim.dll", "$managed\assembly_utils.dll", "$managed\UnityEngine.dll", "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.UI.dll", "$managed\Unity.TextMeshPro.dll", "$managed\gui_framework.dll",
    "$core\BepInEx.dll", "$core\0Harmony.dll"
)
$out = Join-Path $local "dist\chat_fixer"
New-Item -ItemType Directory -Force $out | Out-Null
$dll = Join-Path $out "ValheimChatFixer.dll"
$src = Get-ChildItem (Join-Path $root "src") -Filter *.cs | ForEach-Object { $_.FullName }

$cscArgs = @("-nologo", "-target:library", "-optimize+", "-debug:portable", "-langversion:7.3", "-nostdlib+", "-noconfig",
          "-warn:4", "-out:$dll") + ($refs | ForEach-Object { "-r:$_" }) + $src
& $Csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Mod build failed" }
Write-Host "Built $dll"

if ($SkipTests) { return }

# Offline tests: a .NET Framework console app that loads the real game/mod assemblies (no Unity runtime).
$testDir = Join-Path $local "build\chat_fixer\tests"
New-Item -ItemType Directory -Force $testDir | Out-Null
$testExe = Join-Path $testDir "OfflineTests.exe"
Copy-Item $dll $testDir -Force
Copy-Item "$core\*.dll" $testDir -Force   # Harmony/MonoMod/BepInEx next to the test exe
$testRefs = $refs + @("$dll")
& $Csc -nologo -target:exe -langversion:7.3 -nostdlib+ -noconfig "-out:$testExe" ($testRefs | ForEach-Object { "-r:$_" }) (Join-Path $root "tests\OfflineTests.cs")
if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
& $testExe $ValheimDir
if ($LASTEXITCODE -ne 0) { throw "Offline tests FAILED" }
