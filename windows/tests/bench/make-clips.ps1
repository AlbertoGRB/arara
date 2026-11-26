# Gera windows/tests/bench/clips/<id>.wav a partir de questions.tsv com a voz da OpenAI
# (cicada-cli speak). Precisa de $env:OPENAI_API_KEY. Rodar de windows/: .\tests\bench\make-clips.ps1
$ErrorActionPreference = "Stop"
$bench = Join-Path $PSScriptRoot "."
$clips = Join-Path $bench "clips"
New-Item -ItemType Directory -Force $clips | Out-Null
Import-Csv (Join-Path $bench "questions.tsv") -Delimiter "`t" | ForEach-Object {
    $out = Join-Path $clips ($_.id + ".wav")
    dotnet run --project src/Cicada.Cli -- speak $_.texto $out --provider openai --voice $_.voz
    if ($LASTEXITCODE -ne 0) { throw "falhou: $($_.id)" }
    Write-Output "ok $($_.id)"
}
