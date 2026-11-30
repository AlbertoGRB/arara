# Builds Arara.exe: one self-contained file per architecture, with the UI text, the voiceprint
# model and the sample inside it. -Release also copies it as build\Arara-<version>-Windows-<arch>.exe
# for people to download, and (spec 018) the install folder build\Arara-<version>-Windows-<arch>\
# with its .zip: the app, the VB-Cable installer and the manual, in the order they are installed.
# Without -Release the build is a dev build (records under "Arara Dev").
#   .\scripts\build.ps1            # dev: build\Arara-win-x64\Arara.exe, build\Arara-win-arm64\Arara.exe
#   .\scripts\build.ps1 -Release   # release, plus the copies and folders to download
param([switch]$Release)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$config = if ($Release) { 'Release' } else { 'Debug' }
$version = (Get-Content ..\VERSION -Raw).Trim()
$manual = '..\docs\manual\Manual do Arara.pdf'
if ($Release -and -not (Test-Path $manual)) { throw "no manual: run python scripts\manual-pdf.py first" }
foreach ($rid in 'win-x64', 'win-arm64') {
    $out = "build\Arara-$rid"
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    dotnet publish src/Arara -c $config -r $rid -o $out -p:DebugType=embedded -v quiet -nologo
    if (-not (Test-Path "$out\Arara.exe")) { throw "build failed for $rid" }
    if ($Release) {
        $arch = if ($rid -eq 'win-arm64') { 'ARM64' } else { 'x64' }
        Copy-Item "$out\Arara.exe" "build\Arara-$version-Windows-$arch.exe"
        "build\Arara-$version-Windows-$arch.exe"
        # VB-Cable isn't in the folder: VB-Audio's license doesn't let others hand it out. Its
        # installer downloads the official package and checks it, as the app does.
        $pack = "build\Arara-$version-Windows-$arch"
        if (Test-Path $pack) { Remove-Item -Recurse -Force $pack }
        New-Item -ItemType Directory "$pack\2 - Drivers" | Out-Null
        Copy-Item "$out\Arara.exe" "$pack\1 - Arara.exe"
        Copy-Item 'pacote\Instalar VB-Cable.cmd', 'pacote\instalar-vb-cable.ps1' "$pack\2 - Drivers"
        Copy-Item $manual "$pack\3 - Manual do Arara.pdf"
        # The Arara's license, the credits and the Apache text: the Apache license asks for both in
        # every copy. With .txt, a double-click opens them.
        foreach ($f in 'LICENSE', 'LICENSE-APACHE', 'NOTICE') { Copy-Item "..\$f" "$pack\$f.txt" }
        (Get-Content 'pacote\LEIA-ME.txt' -Raw -Encoding UTF8).Replace('{versao}', $version) | Set-Content "$pack\LEIA-ME.txt" -Encoding UTF8
        if (Test-Path "$pack.zip") { Remove-Item "$pack.zip" }
        Compress-Archive $pack "$pack.zip"
        "$pack.zip"
    }
    "{0}\Arara.exe ({1:N0} MB)" -f $out, ((Get-Item "$out\Arara.exe").Length / 1MB)
}
