# Builds CouplesEmotes.dll from the user's own Valheim install, runs the offline tests and (optionally) deploys it.
#   .\build.ps1                      -> build + tests
#   .\build.ps1 -SkipTests
#   .\build.ps1 -Deploy              -> build and copy to <Valheim>\BepInEx\plugins\CouplesEmotes\
#   .\build.ps1 -GameDir "E:\Valheim" -Deploy
# Needs: Visual Studio / Build Tools 2019+ (MSBuild + Roslyn). No .NET SDK and no NuGet downloads.
param(
    [string]$GameDir = "D:\Steam\steamapps\common\Valheim",
    [switch]$Deploy,
    [switch]$SkipTests,
    # Developer only: compiles the self-driving in-game test (AutoTest.cs). Never deploy such a build to a player.
    [switch]$AutoTest,
    # Developer only: compiles the file-driven diagnostics channel (RemoteControl.cs) for a supervised live test.
    [switch]$Remote
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$repo = Split-Path $root
$local = Join-Path $repo "_local"   # build output, kept out of the mod folder and out of git
$proj = Join-Path $root "CouplesEmotes.csproj"
$lib = Join-Path $local "publicized"
$managed = Join-Path $GameDir "valheim_Data\Managed"
$cecil = Join-Path $GameDir "BepInEx\core\Mono.Cecil.dll"
if (-not (Test-Path $managed)) { throw "Valheim not found at $GameDir" }
if (-not (Test-Path $cecil)) { throw "BepInEx not found in $GameDir (install BepInExPack_Valheim first)" }

# Locate MSBuild via vswhere, fall back to known Build Tools path.
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$msbuild = $null
if (Test-Path $vswhere) {
    $msbuild = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" | Select-Object -First 1
}
if (-not $msbuild) { $msbuild = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\MSBuild.exe" }
if (-not (Test-Path $msbuild)) { throw "MSBuild not found. Install Visual Studio Build Tools (C# workload)." }
$csc = Join-Path (Split-Path $msbuild) "Roslyn\csc.exe"

# 1. Publicizer (tiny Cecil tool) -> publicized game assemblies in _local\publicized (gitignored).
$toolOut = Join-Path $local "build\Publicizer"
New-Item -ItemType Directory -Force $toolOut, $lib | Out-Null
Copy-Item $cecil $toolOut -Force
$pubExe = Join-Path $toolOut "Publicizer.exe"
& $csc -nologo -out:$pubExe -r:(Join-Path $toolOut "Mono.Cecil.dll") (Join-Path $repo "tools\Publicizer\Publicizer.cs")
if ($LASTEXITCODE -ne 0) { throw "Publicizer build failed" }
foreach ($a in "assembly_valheim", "assembly_utils") {
    $src = Join-Path $managed "$a.dll"
    $dst = Join-Path $lib "$a.dll"
    if (-not (Test-Path $dst) -or (Get-Item $src).LastWriteTime -gt (Get-Item $dst).LastWriteTime) {
        & $pubExe $src $dst
        if ($LASTEXITCODE -ne 0) { throw "Publicizing $a failed" }
    }
}

# 2. Build the plugin.
$at = if ($AutoTest) { "true" } else { "false" }
$rc = if ($Remote) { "true" } else { "false" }
& $msbuild $proj /nologo /v:minimal /t:Rebuild /p:Configuration=Release "/p:GameDir=$GameDir" "/p:AutoTest=$at" "/p:Remote=$rc"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
$dist = Join-Path $local "dist\couples_emotes"
New-Item -ItemType Directory -Force $dist | Out-Null
Copy-Item (Join-Path $local "build\couples_emotes\bin\Release\CouplesEmotes.dll") $dist -Force
$dll = Join-Path $dist "CouplesEmotes.dll"
Write-Host "Built $dll"

# 3. Offline tests: a .NET Framework console app (no Unity runtime).
if (-not $SkipTests) {
    $testDir = Join-Path $local "build\couples_emotes\tests"
    New-Item -ItemType Directory -Force $testDir | Out-Null
    $testExe = Join-Path $testDir "OfflineTests.exe"
    $bepinex = Join-Path $GameDir "BepInEx\core\BepInEx.dll"
    Copy-Item $dll, $bepinex $testDir -Force
    $refs = "$managed\mscorlib.dll", "$managed\netstandard.dll", "$managed\System.dll", "$managed\System.Core.dll", "$managed\UnityEngine.CoreModule.dll",
        "$managed\assembly_valheim.dll", "$managed\assembly_utils.dll", $bepinex, $dll
    & $csc -nologo -target:exe -nostdlib+ -noconfig "-out:$testExe" ($refs | ForEach-Object { "-r:$_" }) (Join-Path $root "tests\OfflineTests.cs")
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    & $testExe $GameDir (Join-Path $root "src")
    if ($LASTEXITCODE -ne 0) { throw "Offline tests FAILED" }
}

# 4. Deploy.
if ($Deploy) {
    $dest = Join-Path $GameDir "BepInEx\plugins\CouplesEmotes"
    New-Item -ItemType Directory -Force $dest | Out-Null
    Copy-Item $dll $dest -Force
    $bundleDir = Join-Path $root "assets"
    if (Test-Path (Join-Path $bundleDir "couplesemotes")) { Copy-Item (Join-Path $bundleDir "couplesemotes") $dest -Force }
    Write-Host "Deployed to $dest"
}
