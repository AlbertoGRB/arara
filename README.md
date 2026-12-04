<p align="center">
  <img src="marca/capa.png" alt="Arara, copiloto de conversa para Windows: legenda em português de qualquer chamada, resposta sugerida a partir das suas notas e a sua fala traduzida em voz. Ao lado, a janela da chamada com uma pergunta em inglês traduzida e a sugestão de resposta">
</p>

<p align="center">
  Copiloto de conversa para Windows: legenda em português, sugestão de resposta tirada das suas notas e a sua fala traduzida em voz.
</p>

---

O Arara escuta a chamada, mostra em português o que a outra pessoa diz e, quando ela termina uma pergunta, sugere uma resposta montada só com fatos que você mesmo escreveu. Se você quiser responder no idioma dela, fala em português segurando uma tecla, e a sua fala sai traduzida, em voz, dentro da chamada.

Desenvolvido por Alberto Gabriel sobre o [Cicada](https://github.com/wquguru/cicada), de wquguru (veja [Agradecimentos](#agradecimentos)). O uso precisa de autorização: veja [Licença](#licença).

Vídeos sobre o Arara e os meus outros projetos, explicados para quem não é da área: [@iaexplicadaoficial](https://www.instagram.com/iaexplicadaoficial/), no Instagram.

<p align="center">
  <img src="docs/demonstracao.gif" width="566" alt="A janela da chamada do Arara durante uma entrevista em inglês. A legenda mostra a pergunta da entrevistadora traduzida para o português, e logo abaixo aparece a sugestão de resposta, montada com as notas da candidata. Em seguida, ela segura Ctrl direito e fala em português; as barrinhas acompanham a voz, e a frase sai traduzida para o inglês e é enviada à reunião.">
</p>

<p align="center"><sub>Em tempo real, com uma pessoa inventada e chamadas de verdade à IA. Só foi cortado o começo, antes da primeira fala.</sub></p>

## O que ele faz

- **Ouve qualquer chamada.** Grava o som que o PC toca, menos o próprio app: Meet, Zoom, Teams, Discord, WhatsApp ou um vídeo. Descobre o idioma sozinho e legenda em português.
- **Sugere a resposta.** Busca no seu perfil e nas suas notas do Obsidian e escreve uma resposta curta em primeira pessoa, em português, no idioma da chamada ou nos dois. Responde também a um pedido longo sem ponto de interrogação, como "fale de um projeto seu". Quando as notas não cobrem a pergunta, a sugestão sai marcada como "fora do perfil" e diz o que falta, sem inventar experiência.
- **Fala por você em outro idioma.** Segurando a tecla de falar, você fala em português e a tradução sai em voz pelo microfone virtual (VB-Cable), que você escolhe como microfone no app da chamada.
- **Sabe quem está falando.** Pega o nome quando a pessoa se apresenta, lê a lista de participantes e as legendas do Meet, Teams e Zoom, e aceita correção com um clique.
- **Prepara a entrevista.** Com a vaga e o nome da empresa, pesquisa a empresa (com as fontes) e monta o mapa do que a vaga pede, perguntas prováveis com rascunho e as lacunas que as suas notas não cobrem. Na chamada, o **Roteiro** da vaga destaca o tópico da pergunta que acabou de chegar.
- **Treina com você.** Lê em voz alta as perguntas prováveis da preparação, em português ou no idioma da entrevista, grava a sua resposta e mostra, para cada uma, o que a vaga pede que você cobriu, que fatos das suas notas ficaram de fora e quanto tempo levou.
- **Transforma lacuna em estudo.** A página **Estudar** junta as perguntas que ficaram sem base em todas as chamadas, a mais repetida primeiro. A resposta que você escrever ali, com fatos seus, vira base da próxima sugestão.
- **Mostra o que cada reunião gastou.** O **Painel** da reunião diz os minutos ouvidos, o texto e a voz, o custo estimado, o tempo de cada etapa, se a reserva respondeu e o que foi para a IA em cada sugestão.
- **Guarda a chamada no Obsidian.** A transcrição, as sugestões e as notas usadas vão para uma nota da reunião. As perguntas que ficaram sem base entram numa lista para você estudar.
- **Para sozinho.** Quando o app da reunião larga o microfone, a gravação acaba.

## O que ele não faz

O Arara funciona às claras:
- a janela da chamada e o resto do app aparecem no compartilhamento de tela e na barra de tarefas;
- a voz traduzida é sintética: a principal é uma voz da OpenAI, e a reserva pode ser uma cópia da sua voz feita com IA;
- a sugestão leva alguns segundos e vem escrita para você ler;
- ele não lê a sua tela, não pesquisa na internet durante a chamada nem resolve exercício de código: a resposta fica só com o que você escreveu nas suas notas.

Use onde as pessoas da chamada sabem que você está usando transcrição e IA.

## Privacidade

**Sai do PC, só para os serviços de IA que você escolher.** Cada função (ouvir, sugestões e voz) tem o seu:
- para o serviço de ouvir: o áudio da chamada, incluindo a voz das outras pessoas, para virar texto e tradução;
- para o serviço de sugestões: a conversa, o seu perfil e os trechos das suas notas escolhidos para cada pergunta. Antes de sair, o Arara apaga e-mails, telefones, CPF, CNPJ, chaves de API e senhas;
- para o serviço de voz: o texto da sua fala traduzida;
- na preparação da entrevista: o nome da empresa e o texto da vaga;
- no treino: a sua voz, para virar texto, e cada resposta com os requisitos da vaga e os trechos das suas notas, para o retorno.

Se você tiver uma reserva, ela recebe o mesmo quando o principal falha. O capítulo 14 do manual diz o que vai para cada serviço e onde ele fica.

**Fica no PC:** configurações, gravações, transcrições, o perfil e as notas. As chaves ficam seladas pelo próprio Windows (DPAPI), em `%APPDATA%\Arara`.

A voz e a fala das outras pessoas são dados pessoais. Avise quem está na chamada antes de ligar o Arara.

## Do que precisa

- Windows 10 (versão 2004 ou mais nova) ou Windows 11;
- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0);
- uma chave de IA com crédito: a da [OpenAI](https://platform.openai.com/api-keys) ouve, sugere e fala; o Ling é a alternativa. As outras chaves (voz da ElevenLabs, outros serviços de sugestão) são opcionais, e o capítulo 5 do manual ensina a criar cada uma;
- [VB-Cable](https://vb-audio.com/Cable/), para falar traduzido (gratuito);
- [Obsidian](https://obsidian.md), opcional, para as notas e o registro das chamadas.

## Baixar

Cada versão fica na página de [versões](../../releases): baixe o .zip da sua máquina (x64 na maioria dos PCs, ARM64 nos com Snapdragon), descompacte e siga o LEIA-ME.txt. A pasta tem o Arara, o instalador do VB-Cable e o manual, na ordem em que se instala. O GitHub monta essa pasta sozinho a cada versão nova.

## Manual

O [Manual do Arara](docs/manual/manual.md) ensina a instalar, a ligar o áudio da chamada (headset, fone Bluetooth, microfone de mesa ou notebook) e a usar cada parte do app, com as telas. Cada versão leva o mesmo manual em PDF, na pasta de instalação e dentro do app, no item **Manual de uso** do menu.

## Como rodar

Rodar o Arara precisa de autorização (veja [Licença](#licença)).

```powershell
git clone <este repositório>
cd arara\windows
dotnet run --project src/Arara -- --dev
```

O `--dev` guarda tudo em `%APPDATA%\Arara Dev`. Na primeira abertura, os Primeiros passos pedem as suas chaves de IA, verificam cada uma na hora e deixam escolher o tema: igual ao Windows, claro ou escuro. Depois, a página **Conexões** mostra o que está pronto e o que falta.

No app da chamada, escolha **CABLE Output** como microfone para a sua fala traduzida entrar na chamada.

Testes:

```powershell
cd windows
dotnet build tests/Arara.Tests -c Debug -o build/pt
dotnet build/pt/Arara.Tests.dll
```

Mais detalhes de desenvolvimento em [windows/README.md](windows/README.md).

## Estado

Versão 0.2.0, testada por mim no meu próprio PC. Ainda falta ver numa chamada real:
- se os nomes lidos das legendas do Meet, Teams e Zoom batem;
- se o Meet larga o microfone quando você fica no mudo;
- se o aviso de microfone sem som aparece quando um fone Bluetooth cai no meio da chamada.

Os serviços de sugestão além da OpenAI e a voz da ElevenLabs ainda não foram testados com chave real.

## Desenvolvedor

Desenvolvido por **Alberto Gabriel** ([github.com/AlbertoGRB](https://github.com/AlbertoGRB)).

## Agradecimentos

Ao **wquguru**, por publicar o **[Cicada](https://github.com/wquguru/cicada)** como código aberto. O Arara é baseado no Cicada v1.10.1, sob a Licença Apache 2.0. Do Cicada vêm a captura do som do Windows, a legenda, a interpretação pelo VB-Cable, a identificação das vozes e boa parte da interface. Sobre essa base entraram:
- a OpenAI e outros serviços de IA, com principal e reserva para ouvir, sugerir e falar;
- a sugestão de resposta a partir das notas;
- a preparação de entrevista;
- os nomes da reunião;
- o registro no Obsidian;
- uma interface nova, com tema claro e escuro;
- o manual.

O modelo de voz é o WeSpeaker ResNet34-LM (CC BY 4.0). Veja o [NOTICE](NOTICE).

## Licença

O Arara tem licença fechada, a [Licença do Arara](LICENSE):
- sem pedir, dá para ler o código;
- para instalar, rodar, copiar, modificar, distribuir ou usar partes dele, é preciso autorização por escrito do Alberto Gabriel, pedida pelo [GitHub](https://github.com/AlbertoGRB) ou por mensagem direta no Instagram ([@iaexplicadaoficial](https://www.instagram.com/iaexplicadaoficial/));
- quem recebe autorização conta o que vai fazer e envia as mudanças que fizer no código. Gravações, transcrições, notas e chaves de quem usa nunca entram nisso.

As partes que vieram do Cicada continuam sob a [Licença Apache 2.0](LICENSE-APACHE), e o próprio Cicada segue livre no repositório dele.
