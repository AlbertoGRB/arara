# Instala o VB-Cable, o microfone virtual que leva a voz traduzida do Arara para a chamada.
# O VB-Cable é da VB-Audio (https://vb-audio.com/Cable/): gratuito para quem usa, mas a licença
# não deixa outros distribuírem o pacote. Por isso este script baixa o pacote oficial, confere a
# impressão digital (a mesma que o Arara confere) e só então abre o instalador da VB-Audio, que
# pede permissão de administrador uma vez. O pacote fica guardado na pasta VB-Cable, ao lado.
$ErrorActionPreference = 'Stop'
$url = 'https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip'
$sha256 = 'b950e39f01af1d04ea623c8f6d8eb9b6ea5c477c637295fabf20631c85116bfb'

$folder = Join-Path $PSScriptRoot 'VB-Cable'
$zip = Join-Path $folder 'VBCABLE_Driver_Pack45.zip'
New-Item -ItemType Directory -Force $folder | Out-Null

function Test-Package { (Test-Path $zip) -and (Get-FileHash $zip -Algorithm SHA256).Hash -eq $sha256 }

if (-not (Test-Package)) {
    Write-Host 'Baixando o VB-Cable do site da VB-Audio...'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    try { Invoke-WebRequest $url -OutFile $zip -UseBasicParsing }
    catch { Write-Host 'Não deu para baixar. Confira a internet e tente de novo.'; exit 1 }
}
if (-not (Test-Package)) {
    Remove-Item $zip -ErrorAction SilentlyContinue
    Write-Host 'O pacote baixado não é o esperado. Por segurança, nada foi instalado.'
    exit 1
}

$unpacked = Join-Path $folder 'pacote'
Expand-Archive $zip $unpacked -Force
# O instalador x64 também instala o driver ARM64 no Windows em ARM.
$setup = Join-Path $unpacked $(if ([Environment]::Is64BitOperatingSystem) { 'VBCABLE_Setup_x64.exe' } else { 'VBCABLE_Setup.exe' })
Write-Host 'Abrindo o instalador da VB-Audio. Clique em "Install Driver" e confirme a permissão do Windows.'
try { Start-Process $setup -Verb RunAs -Wait }
catch { Write-Host 'A permissão de administrador foi recusada. Nada foi instalado.'; exit 1 }
Write-Host ''
Write-Host 'Pronto. Se o Windows pedir, reinicie o PC.'
Write-Host 'Se o som do PC sumir, abra o Arara: em Configurações > Interpretação, o botão "Restaurar o som" devolve a saída para o seu fone ou alto-falante.'
