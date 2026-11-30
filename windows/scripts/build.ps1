# Builds Arara.exe: one self-contained file per architecture, with the UI text, the voiceprint
# model and the sample inside it. -Release also copies it as build\Arara-<version>-Windows-<arch>.exe
# for people to download; without it the build is a dev build (records under "Arara Dev").
#   .\scripts\build.ps1            # dev: build\Arara-win-x64\Arara.exe, build\Arara-win-arm64\Arara.exe
#   .\scripts\build.ps1 -Release   # release, plus the copies to download
param([switch]$Release)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$config = if ($Release) { 'Release' } else { 'Debug' }
$version = (Get-Content ..\VERSION -Raw).Trim()
foreach ($rid in 'win-x64', 'win-arm64') {
    $out = "build\Arara-$rid"
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    dotnet publish src/Arara -c $config -r $rid -o $out -p:DebugType=embedded -v quiet -nologo
    if (-not (Test-Path "$out\Arara.exe")) { throw "build failed for $rid" }
    if ($Release) {
        $arch = if ($rid -eq 'win-arm64') { 'ARM64' } else { 'x64' }
        Copy-Item "$out\Arara.exe" "build\Arara-$version-Windows-$arch.exe"
        "build\Arara-$version-Windows-$arch.exe"
    }
    "{0}\Arara.exe ({1:N0} MB)" -f $out, ((Get-Item "$out\Arara.exe").Length / 1MB)
}
