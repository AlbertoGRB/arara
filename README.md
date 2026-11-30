<p align="center">
  <img src="marca/arara.png" width="160" alt="Logo do Arara: uma arara-azul com ondas de som saindo do bico">
</p>

<h1 align="center">Arara</h1>

<p align="center">
  Copiloto de conversa para Windows: legenda em português, sugestão de resposta tirada das suas notas e a sua fala traduzida em voz.
</p>

---

O Arara escuta a chamada, mostra em português o que a outra pessoa diz e, quando ela termina uma pergunta, sugere uma resposta montada só com fatos que você mesmo escreveu. Se você quiser responder no idioma dela, fala em português segurando uma tecla, e a sua fala sai traduzida, em voz, dentro da chamada.

É um projeto de estudo do Alberto Gabriel, feito sobre o [Cicada](https://github.com/wquguru/cicada), de wquguru (veja [Créditos](#créditos)).

## O que ele faz

- **Ouve qualquer chamada.** Grava o som que o PC toca, menos o próprio app: Meet, Zoom, Teams, Discord, WhatsApp ou um vídeo. Descobre o idioma sozinho e legenda em português.
- **Sugere a resposta.** Busca no seu perfil e nas suas notas do Obsidian e escreve um parágrafo em primeira pessoa. Quando as notas não cobrem a pergunta, a sugestão sai marcada como "fora do perfil" e diz o que falta, sem inventar experiência.
- **Fala por você em outro idioma.** Segurando a tecla de falar, você fala em português e a tradução sai em voz pelo microfone virtual (VB-Cable), que você escolhe como microfone no app da chamada.
- **Sabe quem está falando.** Pega o nome quando a pessoa se apresenta, lê a lista de participantes e as legendas do Meet, Teams e Zoom, e aceita correção com um clique.
- **Prepara a entrevista.** Com a vaga e o nome da empresa, pesquisa a empresa (com as fontes) e monta o mapa do que a vaga pede, perguntas prováveis com rascunho e as lacunas que as suas notas não cobrem.
- **Guarda a chamada no Obsidian.** A transcrição, as sugestões e as notas usadas vão para uma nota da reunião. As perguntas que ficaram sem base entram numa lista para você estudar.
- **Para sozinho.** Quando o app da reunião larga o microfone, a gravação acaba.

## O que ele não faz

O Arara funciona às claras:
- a janela da chamada e o resto do app aparecem no compartilhamento de tela e na barra de tarefas;
- a voz traduzida é sintética, não é a sua;
- a sugestão leva alguns segundos e vem escrita para você ler;
- ele não pesquisa na internet durante a chamada nem resolve exercício de código: a resposta fica só com o que você escreveu nas suas notas.

Use onde as pessoas da chamada sabem que você está usando transcrição e IA.

## Privacidade

**Sai do PC, para a OpenAI (EUA):**
- o áudio da chamada, para virar texto, incluindo a voz das outras pessoas;
- a sua fala, para ser traduzida e virar voz;
- os trechos das suas notas escolhidos para cada pergunta. Antes de sair, o Arara apaga e-mails, telefones, CPF, CNPJ, chaves de API e senhas;
- na preparação da entrevista, o nome da empresa e o texto da vaga.

Se você puser um serviço de reserva nas configurações, ele recebe o mesmo quando a OpenAI falha.

**Fica no PC:** configurações, gravações, transcrições, o perfil e as notas. A chave da OpenAI fica selada pelo próprio Windows (DPAPI), em `%APPDATA%\Arara`.

A voz e a fala das outras pessoas são dados pessoais. Avise quem está na chamada antes de ligar o Arara.

## Do que precisa

- Windows 10 (versão 2004 ou mais nova) ou Windows 11;
- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0);
- uma chave da [OpenAI](https://platform.openai.com/api-keys) com crédito;
- [VB-Cable](https://vb-audio.com/Cable/), para falar traduzido (gratuito);
- [Obsidian](https://obsidian.md), opcional, para as notas e o registro das chamadas.

## Manual

O [Manual do Arara](docs/manual/manual.md) ensina a instalar, a ligar o áudio da chamada (headset, fone Bluetooth, microfone de mesa ou notebook) e a usar cada parte do app, com as telas. Cada versão leva o mesmo manual em PDF, na pasta de instalação e dentro do app, no item **Manual de uso** do menu.

## Como rodar

```powershell
git clone <este repositório>
cd arara\windows
dotnet run --project src/Arara -- --dev
```

O `--dev` guarda tudo em `%APPDATA%\Arara Dev`. Na primeira abertura, o app pede a chave da OpenAI e mostra, na página **Conexões**, o que está pronto e o que falta.

No app da chamada, escolha **CABLE Output** como microfone para a sua fala traduzida entrar na chamada.

Testes:

```powershell
cd windows
dotnet build tests/Arara.Tests -c Debug -o build/pt
dotnet build/pt/Arara.Tests.dll
```

Mais detalhes de desenvolvimento em [windows/README.md](windows/README.md).

## Estado

Versão 0.1.0, testada por mim no meu próprio PC. Ainda falta ver numa chamada real:
- se os nomes lidos das legendas do Meet, Teams e Zoom batem;
- se o Meet larga o microfone quando você fica no mudo.

## Créditos

O Arara é baseado no **[Cicada](https://github.com/wquguru/cicada) v1.10.1**, de **wquguru**, sob a Licença Apache 2.0. Do Cicada vêm a captura do som do Windows, a legenda, a interpretação pelo VB-Cable, a identificação das vozes e boa parte da interface. Sobre essa base entraram:
- a OpenAI como serviço;
- a sugestão de resposta a partir das notas;
- a preparação de entrevista;
- os nomes da reunião;
- o registro no Obsidian;
- uma interface nova.

O modelo de voz é o WeSpeaker ResNet34-LM (CC BY 4.0). Veja o [NOTICE](NOTICE).

## Licença

[Apache 2.0](LICENSE), a mesma do Cicada.
