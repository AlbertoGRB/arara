# Arara para Windows: desenvolvimento

O app é C# com .NET 10 e WPF, com a interface escrita em código (sem XAML) e sem pacotes NuGet.

## Pastas

| Pasta | O que tem |
|---|---|
| `src/Arara.Core` | O motor sem interface (`net10.0`): ouvir, legendar, sugerir, a base do Obsidian, os nomes da reunião, as configurações. |
| `src/Arara` | O app do Windows: bandeja, janela da chamada, janela principal, configurações, primeira configuração, instalador. |
| `src/Arara.Cli` | Linha de comando para medir a velocidade com clipes WAV (`bench`). |
| `tests/Arara.Tests` | Os testes: um programa de console que acha os métodos de `Tests` por reflexão, sem framework. |
| `scripts/` | `build.ps1` (o exe), `araractl.ps1` (comandos do modo dev), `strings.py` (textos sem tradução), `compress-voiceprint.py` (o modelo de voz). |

Os textos vêm de `../Resources/*.lproj/Localizable.strings` e de `src/Arara/Strings/*.lproj/Windows.strings`. A chave de cada texto é a frase original em chinês, de onde o projeto veio (veja o README da raiz).

## Comandos

A partir desta pasta (`windows/`):

```powershell
dotnet run --project src/Arara -- --dev                      # abre em modo dev (%APPDATA%\Arara Dev)
dotnet build tests/Arara.Tests -c Debug -o build/pt          # compila os testes
dotnet build/pt/Arara.Tests.dll                              # roda os testes
.\scripts\build.ps1 -Release                                 # build\Arara-<versão>-Windows-x64.exe e -ARM64.exe
python scripts/strings.py                                    # lista texto de interface sem tradução
```

O exe é o app inteiro. O de release, aberto fora de `%LOCALAPPDATA%\Programs\Arara`, ele se instala ali, cria o atalho no menu Iniciar e se registra em Configurações › Apps.

## Modo dev

O `--dev` usa outra pasta de dados e abre um canal de comandos. Com o app aberto, rode:

```powershell
.\scripts\araractl.ps1 state                       # o estado em JSON
.\scripts\araractl.ps1 silentlisten pt-BR           # ouvir sem som...
.\scripts\araractl.ps1 heard "v2:Can you tell me about your last project?"   # ...e "ouvir" uma frase
.\scripts\araractl.ps1 connections                 # a página Conexões
.\scripts\araractl.ps1 page preparar               # trocar de página
```

A lista completa está no começo de `scripts/araractl.ps1` e no `switch` de comandos em `src/Arara/App.cs`. O log fica em `%TEMP%\arara-dev-debug.log`, com tempos e estados, nunca com texto da reunião nem a chave.

## Regras que os testes guardam

- Nenhuma janela some da captura de tela (`NoWindowStaysOutOfTheCapture`).
- A sugestão só usa fatos do perfil e das notas; o que elas não cobrem sai como "fora do perfil".
- Antes de um trecho das notas sair do PC, saem e-mails, telefones, CPF, CNPJ, chaves e senhas (`VaultBase.Clean`).
- O nome antigo não volta (`NoOldNameIsLeft`).
