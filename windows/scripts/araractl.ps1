# Sends one debug command to a running dev build (Arara.exe --dev) and prints its JSON state.
#   .\araractl.ps1 state | start | stop | end | notesproblem failed | sample | feed C:\clip.wav | view subtitles | show records | hide notes | quit
#   AI 服务: provider ling|openrouter|zenmux|custom | switchtoling (a status line's 改用 Ling) | ai-model hear|text|voice|notes <id> | ai-notes same|own [address] | ai-custom-only on|off | show settings ai models
#   AI 服务检查: ai-check | ai-check-sim <unreachable|invalidKey|noCredit|mgmtKey|noModel|noJSON|deaf|busy|serverError|lowBalance|off> (state › ai.check: every step)
#   结束会议: calls zoom.exe=Zoom|none|real | realcalls | endtimes <silence> <countdown> <grace>|off | endkeep
#   改正听错的词: silentlisten zh-CN | heard <text> | fixstate | fixanswer yes|no | fixlater | fixrevert <line> | fixedit <line>=<text>[|one][|keep0] | fixundo | vocabadd Morpho=莫拉 | vocabstate (… @<id> for another meeting)
#   Arara: connections | page inicio|preparar|reunioes|configuracoes | heard v2:<frase> | namevoice <n> <nome> | participants a,b | caption Nome|texto | prep Empresa|texto
#     (quote anything with a comma or a "|": PowerShell would split it)
#   存到文件夹: export [state] | export on | off | folder C:\Notes\Arara | choose (the 存到哪里 dialog) | all (也存一份) | retry   (state › export too); rename <id> <title>
param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Command)
$pipe = New-Object System.IO.Pipes.NamedPipeClientStream(".", "arara-dev", [System.IO.Pipes.PipeDirection]::InOut)
$pipe.Connect(3000)
$writer = New-Object System.IO.StreamWriter($pipe); $writer.AutoFlush = $true
$reader = New-Object System.IO.StreamReader($pipe)
$writer.WriteLine(($Command -join " "))
$reader.ReadLine()
$pipe.Dispose()
