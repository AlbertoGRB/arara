# Manual do Arara

Este manual mostra como instalar o Arara, ligar o áudio da chamada e usar cada parte do app. As telas são do próprio Arara, com uma pessoa e uma reunião inventadas (Mariana Souza, numa entrevista com a Laura).

O manual também vem em PDF: na pasta de instalação (`3 - Manual do Arara.pdf`) e dentro do app, no item **Manual de uso** do menu à esquerda. Ele abre sem internet.

## 1. O que o Arara faz e o que ele não faz

O Arara é um copiloto de conversa para Windows. Ele ajuda em chamadas em outro idioma, como uma entrevista de emprego em inglês.

### O que ele faz

- **Ouve a chamada.** Pega o som que o PC toca (Meet, Zoom, Teams, Discord, WhatsApp, Slack ou um vídeo), descobre o idioma sozinho e mostra em português o que a outra pessoa disse.
- **Sugere a resposta.** Quando a outra pessoa termina uma pergunta (ou um pedido longo, como "fale de um projeto seu"), o Arara monta uma resposta curta, em português ou no idioma da chamada, só com fatos que você escreveu no seu perfil e nas suas notas.
- **Fala por você em outro idioma.** Você segura uma tecla (Ctrl direito), fala em português, e a chamada ouve a sua fala traduzida, em voz, cerca de 2 segundos depois de você soltar.
- **Prepara a entrevista.** Antes da chamada, pesquisa a empresa, liga cada requisito da vaga aos seus projetos e escreve rascunhos das perguntas prováveis.
- **Guarda cada reunião.** Transcrição, resumo, as sugestões e as perguntas que ficaram sem resposta nas suas notas, numa pasta que o Obsidian lê.

### O que ele não faz

O Arara funciona às claras:
- a janela da chamada e o resto do app aparecem quando você compartilha a tela e ficam na barra de tarefas; não existe modo invisível;
- a voz traduzida é uma voz de IA, não a sua (a não ser que você grave a sua, no capítulo 10);
- ele não lê a sua tela, não pesquisa na internet durante a chamada e não resolve exercícios de código;
- ele não inventa experiência: quando as suas notas não cobrem a pergunta, a sugestão diz isso e a pergunta vai para a lista de "Perguntas sem base".

### Uso responsável

- **Avise as pessoas da chamada** de que você usa transcrição, tradução e IA. Numa entrevista, combine antes com quem vai entrevistar.
- **A fala das outras pessoas sai do PC** para o serviço de IA, para virar texto (capítulo 14). Voz e fala são dados pessoais: peça licença antes de ligar o Arara.
- **A sugestão é um rascunho.** Responda com o que é verdade sobre você.

## 2. Do que você precisa

| O quê | Obrigatório? | Observação |
|---|---|---|
| Windows 10 (versão 2004 ou mais nova) ou Windows 11 | sim | PC comum (x64) ou com processador ARM (ARM64). |
| Internet | sim | O som vira texto num serviço de IA. |
| Conta e chave de um serviço de IA | sim | A OpenAI é o serviço recomendado. O Ling é a alternativa. Capítulo 5. |
| Fones de ouvido | recomendado | Com caixa de som também funciona, mas a outra pessoa pode ouvir o próprio eco. Capítulo 6. |
| Microfone | só para falar | Headset (USB, com fio ou Bluetooth), microfone de mesa ou o do notebook. |
| VB-Cable (microfone virtual) | só para falar | Gratuito. Leva a sua voz para a chamada. Capítulo 6. |
| App da reunião | sim | O que você já usa: Meet, Zoom, Teams, Discord, WhatsApp, Slack. |
| Obsidian | não | O Arara lê uma pasta de notas para montar as respostas. O Obsidian ajuda a escrever essas notas. |

## 3. Instalação

Cada versão do Arara sai como uma pasta, também em `.zip`, com tudo na ordem em que se instala:

```
Arara-<versão>-Windows-x64\
├─ LEIA-ME.txt                  a ordem, em 4 passos
├─ 1 - Arara.exe                instala e abre o Arara
├─ 2 - Drivers\
│  ├─ Instalar VB-Cable.cmd     baixa, confere e abre o instalador oficial
│  └─ instalar-vb-cable.ps1     o mesmo, para quem quiser ler o que roda
├─ 3 - Manual do Arara.pdf      este manual
├─ LICENSE.txt                  a licença do Arara (capítulo 16)
├─ LICENSE-APACHE.txt           a licença das partes que vieram do Cicada
└─ NOTICE.txt                   créditos e agradecimentos
```

Se o seu PC tiver processador ARM (alguns notebooks com Snapdragon), use a pasta que termina em `ARM64`.

### Passo 1: instalar o Arara

1. Abra **1 - Arara.exe** e clique em **Instalar**.
2. Se o Windows mostrar "O Windows protegeu o computador", clique em **Mais informações** e depois em **Executar assim mesmo**. O aviso aparece porque o Arara ainda não tem assinatura digital.
3. O Arara se instala só para o seu usuário, em `%LOCALAPPDATA%\Programs\Arara`, sem pedir administrador. Ele já traz tudo o que precisa para rodar.

Depois de instalado, ele abre os Primeiros passos (capítulo 4).

### Passo 2: instalar o VB-Cable (só para falar na chamada)

Pule este passo se você só quer ouvir e ler as legendas.

1. Abra **2 - Drivers\Instalar VB-Cable.cmd**.
2. Ele baixa o pacote oficial do site da VB-Audio, confere a impressão digital do arquivo (se não for o pacote certo, ele para e não instala nada) e abre o instalador da VB-Audio.
3. O Windows pede permissão de administrador uma vez. Clique em **Sim** e depois em **Install Driver**.
4. Reinicie o PC se o instalador pedir.

O pacote fica guardado em `2 - Drivers\VB-Cable\`, para reinstalar sem baixar de novo. O mesmo botão de instalar existe no passo 4 dos Primeiros passos.

> O VB-Cable não vem dentro da pasta porque a licença da VB-Audio não deixa outras pessoas distribuírem o pacote. Para quem usa, ele é gratuito.

## 4. Primeiros passos

Na primeira abertura, o Arara mostra quatro telas. Você pode voltar a elas depois em **Configurações › Conexões › Primeiros passos**.

### Chaves e tema

Aqui entram todas as suas chaves de uma vez (como criar cada uma: capítulo 5). Para ouvir a chamada, basta a da OpenAI ou a do Ling. As outras são opcionais e também podem entrar depois, em Configurações.

1. Em cada serviço, cole a chave no campo, ou clique em **Colar e verificar**. O Arara confere a chave na hora:
   - em verde, "verificada";
   - em vermelho, o motivo da recusa (por exemplo, "sem crédito na conta").
2. O ícone ao lado de cada linha abre o site onde a chave é criada.
3. Se você colar a chave na linha errada, o Arara reconhece de quem ela é e a guarda no lugar certo.
4. No alto, escolha o **Tema**:
   - **Igual ao Windows** (o padrão) segue o modo claro ou escuro do Windows;
   - **Claro** e **Escuro** fixam um dos dois.

   Depois, o tema fica no pé do menu à esquerda da janela do Arara, em **Tema**. Ali, **Windows** é o mesmo que "Igual ao Windows".

![Primeiro passo: as chaves de cada serviço e o tema](img/passo-1.png)

Embaixo, **Como fica** mostra o que o Arara vai usar com as chaves verificadas. Ele mostra o serviço principal e a reserva de cada função: ouvir, sugestões e voz. Por exemplo, com OpenAI e ElevenLabs:
- a OpenAI ouve e sugere;
- a ElevenLabs fala a tradução, com a OpenAI de reserva.

**Continuar** fica liberado quando a chave da OpenAI ou a do Ling está verificada. Tudo isso pode ser mudado depois em **Configurações › Serviço de IA**.

![Como fica: o principal e a reserva de cada função](img/passo-1-plano.png)

Quem usa OpenRouter ou ZenMux clica em **Usar OpenRouter ou ZenMux**, no rodapé.

### Áudio

O Arara ouve o que o seu PC reproduz: o som da chamada que sai nos seus fones ou na caixa de som. Ele só grava o som, nunca a tela, e o Windows não pede permissão para isso.

Clique em **Tocar um som de teste**. Se a barrinha se mexer, o Arara está ouvindo.

![Segundo passo: o Arara ouve o som do PC](img/passo-2.png)

### Testar

Clique em **Reproduzir exemplo**: toca uma reunião curta em inglês, e a janela do resumo aparece à direita com as legendas em português.

![Terceiro passo: um exemplo de 9 segundos em inglês](img/passo-3.png)

### Interpretação

Só para quem vai falar em outro idioma na chamada:
1. instale o microfone virtual (VB-Cable), se ainda não instalou pela pasta;
2. no app da reunião, escolha **CABLE Output** como microfone (capítulo 6 mostra onde);
3. segure **Ctrl direito**, diga algo e solte.

Se não precisar agora, clique em **Agora não**.

![Quarto passo: microfone virtual e a tecla de falar](img/passo-4.png)

### Pronto

O Arara fica no canto direito da barra de tarefas, perto do relógio. O Windows esconde ícones novos embaixo da setinha **^**: arraste o ícone do Arara para perto do relógio, para ele ficar à vista durante as reuniões.

A tela mostra também as 8 conexões, com uma bolinha de cor em cada:
- verde: pronta;
- amarelo: funciona, mas pede atenção;
- vermelho: falta para a chamada.

**Ver conexões** abre a página com o botão que resolve cada uma.

Dois atalhos funcionam em qualquer app:
- **Ctrl + Alt + L**: começa ou para de ouvir;
- **Ctrl direito** (segurar): fala na chamada no outro idioma.

Este manual fica sempre à mão no item **Manual de uso**, o último do menu à esquerda da janela do Arara.

![Último passo: o ícone na barra de tarefas e os atalhos](img/passo-5.png)

## 5. Chaves de IA

O Arara não tem servidor próprio: ele fala direto com o serviço de IA que você escolher, usando a sua conta. Cada serviço cobra pelo uso na sua conta, conforme o modelo escolhido. Os preços mudam com o tempo; veja-os no site de cada um.

A chave fica guardada só neste PC, na sua conta do Windows, criptografada pelo próprio Windows, e só é enviada para o serviço dono dela.

### Onde criar cada chave

| Serviço | Para quê | Onde criar a chave |
|---|---|---|
| **OpenAI** (recomendado) | ouvir e traduzir, sugestões, voz, preparar entrevista | [platform.openai.com/api-keys](https://platform.openai.com/api-keys) |
| **Ling** | ouvir e traduzir, sugestões e a sua própria voz | [chat.ant-ling.com/platform/api](https://chat.ant-ling.com/platform/api) |
| **ElevenLabs** (opcional) | voz traduzida, com as vozes da sua conta | [elevenlabs.io/app/settings/api-keys](https://elevenlabs.io/app/settings/api-keys) |
| **Gemini** (opcional) | só sugestões | [aistudio.google.com/apikey](https://aistudio.google.com/apikey) |
| **Claude** (opcional) | só sugestões | [platform.claude.com/settings/keys](https://platform.claude.com/settings/keys) |
| **DeepSeek** (opcional) | só sugestões; os servidores ficam na China | [platform.deepseek.com/api_keys](https://platform.deepseek.com/api_keys) |
| **OpenRouter** ou **ZenMux** (opcional) | um só cadastro que dá acesso a vários modelos | [openrouter.ai/settings/keys](https://openrouter.ai/settings/keys) · [zenmux.ai/settings/keys](https://zenmux.ai/settings/keys) |

### Criar a chave da OpenAI, passo a passo

1. Entre em [platform.openai.com](https://platform.openai.com) com a sua conta (ou crie uma).
2. Em **Billing**, adicione crédito. Sem crédito, a chave é recusada.
3. Abra **API keys** e clique em **Create new secret key**. Dê um nome, por exemplo "Arara".
4. Copie a chave (começa com `sk-`). Ela só aparece uma vez.
5. No Arara, cole em **Configurações › Serviço de IA** (ou no primeiro passo) e clique em **Colar e verificar**.

### Serviço por função

Em **Configurações › Serviço de IA**, cada função tem um serviço principal e uma reserva:
- **Ouvir e traduzir**: transforma o som da chamada em texto e tradução;
- **Sugestões**: escreve a resposta sugerida;
- **Voz**: fala a sua tradução na chamada.

Se o principal falhar (sem conexão, tempo esgotado, chave recusada ou sem crédito), a reserva assume sozinha, e o principal volta a ser tentado depois de 1 minuto. Para cada serviço escolhido, aparece embaixo um cartão para colar a chave dele.

![Serviço de IA: principal e reserva por função, e as chaves](img/servico-ia.png)

**Verificar de novo** confere a chave e mostra quanto o serviço levou para responder. Embaixo, "O que funciona agora" mostra o que cada parte do app está usando.

### Voz da ElevenLabs

1. Crie a chave no site da ElevenLabs.
2. Em **Configurações › Serviço de IA › Voz**, escolha uma voz da ElevenLabs no menu.
3. Cole a chave no cartão que aparece embaixo e clique em **Colar e verificar**.

O Arara lê as vozes da sua conta: as que você criou ou clonou no site da ElevenLabs aparecem primeiro.

## 6. Ligações de áudio e o VB-Cable

Para ouvir a chamada, o Arara não precisa de nada: ele ouve o que o PC toca. O VB-Cable só entra quando você quer **falar** na chamada pelo Arara.

### Como o som anda

O VB-Cable é um par de aparelhos de som virtuais. O que entra no **CABLE Input** sai no **CABLE Output**. O Arara manda a sua voz para o CABLE Input, e o app da reunião usa o CABLE Output como microfone.

![Como o som anda: a sua voz pelo VB-Cable até a chamada, e a voz deles até os seus fones](img/ligacoes.svg)

O Arara passa a sua voz para a chamada o tempo todo, direto, sem tradução. Quando você segura Ctrl direito, a sua voz direta para, e a chamada ouve só a tradução. Depois que a tradução termina de tocar, a voz direta volta. Assim você usa o mesmo microfone para falar português (ou o idioma da chamada) e para falar traduzido, sem trocar nada no app da reunião.

### As três escolhas, em qualquer tipo de ligação

| Onde | Opção | Escolha |
|---|---|---|
| App da reunião | **Microfone** | **CABLE Output (VB-Audio Virtual Cable)** |
| App da reunião | **Alto-falante** | os seus fones ou a sua caixa de som (nunca o CABLE Input) |
| Arara, em **Configurações › Interpretação** | **Meu microfone** | o seu microfone de verdade, ou "Padrão do Windows" |
| Arara, em **Configurações › Interpretação** | **A voz traduzida sai em** | **CABLE Input (VB-Audio Virtual Cable)** |

![Interpretação: a tecla de falar, os idiomas, a voz e o microfone](img/interpretacao.png)

### Onde fica a opção de microfone no app da reunião

- **Google Meet**: na chamada, clique nos três pontinhos › **Configurações › Áudio**. Em **Microfone**, escolha **CABLE Output**. Em **Alto-falantes**, escolha os seus fones ou a caixa.
- **Zoom**: clique na setinha ao lado do botão de microfone (canto inferior esquerdo). Em **Selecionar um microfone**, escolha **CABLE Output**. Em **Selecionar um alto-falante**, os seus fones ou a caixa.
- **Microsoft Teams**: clique em **Mais** (três pontinhos) › **Configurações › Configurações do dispositivo**. Em **Microfone**, **CABLE Output**. Em **Alto-falante**, os seus fones ou a caixa.
- **Discord**: **Configurações de usuário › Voz e vídeo**. **Dispositivo de entrada**: CABLE Output. **Dispositivo de saída**: os seus fones ou a caixa.
- **WhatsApp e Slack**: nas configurações de áudio ou de chamada de cada um, a mesma regra: microfone = CABLE Output, alto-falante = os seus fones ou a caixa.

### Cada tipo de aparelho

**Headset USB** (fone com microfone, ligado na USB)
- No Arara, "Meu microfone": o microfone do headset.
- No app da reunião, alto-falante: o headset.
- É a ligação mais simples e a que tem menos eco.

**Fone com fio e microfone** (um plugue P2 de 4 polos, ou dois plugues, rosa e verde)
- No Arara, "Meu microfone": o "Microfone" da placa de som (Realtek ou outra).
- No app da reunião, alto-falante: "Fones de ouvido" da mesma placa.

**Fone Bluetooth**
- No Arara, "Meu microfone": o microfone do fone (o nome costuma ter "Hands-Free" ou "Viva-voz").
- No app da reunião, alto-falante: o mesmo fone.
- Saiba que, enquanto o microfone de um fone Bluetooth está aberto, o Windows passa o fone para o modo de viva-voz: o som fica com qualidade de telefone. Isso é do Bluetooth, não do Arara. Para um som melhor, use o microfone do notebook ou um microfone USB e deixe o fone Bluetooth só para ouvir.

**Microfone de mesa com caixa de som**
- No Arara, "Meu microfone": o microfone de mesa.
- No app da reunião, alto-falante: a caixa de som.
- O Arara tenta tirar o eco da caixa antes de mandar a sua voz para a chamada. Se o Windows não oferecer o cancelamento de eco para esse microfone, a página Conexões avisa em amarelo, e a outra pessoa pode ouvir a própria voz de volta. Nesse caso, use fones.

**Notebook sozinho** (microfone e alto-falantes do próprio notebook)
- No Arara, "Meu microfone": "Padrão do Windows" ou o microfone interno.
- No app da reunião, alto-falante: os alto-falantes do notebook.
- Funciona como a caixa de som: com eco possível. Fones resolvem.

### O que você precisa saber

- **Leva cerca de 2 segundos** para a sua voz começar a passar depois que o app da reunião abre o CABLE Output. Espere a chamada conectar antes de falar.
- **Não escolha o CABLE Output como "Meu microfone" no Arara.** Ele nem aparece na lista: seria o Arara ouvindo a si mesmo.
- **Se você fechar o Arara durante a chamada**, a outra pessoa deixa de ouvir você, porque o app da reunião continua no CABLE Output. O Arara pergunta antes de fechar. Se precisar fechar, troque o microfone no app da reunião para o seu microfone de verdade.
- **A página Conexões confere tudo isso** (capítulo 12): se o app da reunião não está no CABLE Output, ou se o alto-falante dele está no CABLE Input, ela mostra em vermelho e diz o que trocar.

## 7. Seu perfil e a base das respostas

A sugestão só usa fatos que você escreveu. Eles vêm de dois lugares.

### O perfil (`profile.md`)

Um arquivo de texto com quem você é: cargo, anos de experiência, tecnologias, idiomas, o que você procura. Ele fica na pasta de dados do Arara:

```
%APPDATA%\Arara\profile.md
```

Para abrir a pasta, cole `%APPDATA%\Arara` na barra de endereço do Explorador de Arquivos. Crie o arquivo com o Bloco de Notas. Um exemplo:

```markdown
# Mariana Souza

Desenvolvedora full stack, 6 anos de experiência.
React, Node.js, TypeScript e PostgreSQL.
Gosta de produtos de saúde e de times pequenos. Inglês avançado.
```

### As notas (o cofre do Obsidian)

Um cofre do Obsidian é só uma pasta com arquivos `.md`. O Arara lê as notas de algumas pastas desse cofre e, a cada pergunta, escolhe os trechos que falam do assunto.

Em **Configurações › Base das respostas**:
- **Trocar…** escolhe a pasta do cofre;
- **Desligar** faz a sugestão usar só o `profile.md`;
- o texto embaixo do cartão diz quais pastas do cofre entram.

![Base das respostas: o cofre de onde saem as respostas](img/base.png)

As pastas lidas ficam em `vaultFolders`, no arquivo `%APPDATA%\Arara\settings.json`. Para trocar, feche o Arara, edite a lista com o Bloco de Notas (por exemplo, `"vaultFolders": ["perfil", "projetos"]`) e abra o Arara de novo. Entram só as notas dessas pastas, sem as subpastas e sem as reuniões exportadas.

Dicas para notas que viram boas respostas:
- uma nota por projeto, com o problema, o que você fez, a tecnologia e um número de resultado ("de zero a 40 clínicas", "as faltas caíram 30%");
- escreva em frases curtas e verdadeiras;
- antes de sair do PC, o Arara apaga dos trechos e-mails, telefones, CPF, CNPJ e chaves.

## 8. Preparar uma entrevista

Antes da chamada, abra **Preparar entrevista** (se já houver uma preparação, clique em **Nova**), escreva o nome da empresa, cole o texto da vaga e clique em **Preparar**.

![Preparar entrevista: a empresa e o texto da vaga](img/preparar.png)

O Arara:
1. pesquisa a empresa na internet uma vez, agora, e guarda as fontes;
2. liga cada requisito da vaga ao que você tem nas notas (**Mapa da vaga**, com "forte", "parcial" ou sem base);
3. escreve as **Perguntas** prováveis, com um rascunho de resposta feito só com os seus fatos;
4. lista as **Lacunas**: o que a vaga pede e as suas notas não cobrem.

Depois, clique em **Usar nesta entrevista**. Durante a chamada, a sugestão passa a conhecer a empresa, o cargo e os requisitos, e a janela da chamada mostra "Entrevista preparada" e o **Roteiro** da vaga (capítulo 9). Os rascunhos ficam só na nota da preparação. **Parar de usar** desliga.

Nada é pesquisado durante a chamada: a pesquisa acontece só aqui, antes.

### Treinar em voz alta

Na aba **Treinar** da preparação, o Arara faz as perguntas prováveis em voz alta e você responde no microfone, como na entrevista:
1. escolha o **Idioma** (português ou o da entrevista; as perguntas são traduzidas antes de começar) e quantas **Perguntas**;
2. clique em **Começar o treino**. O Arara lê a pergunta pelo alto-falante; **Responder já** corta a leitura;
3. responda. As barrinhas mostram que o microfone ouve você, e o relógio conta até 3 minutos. Clique em **Terminei** (ou **Pular**) para ir à próxima;
4. no fim, cada resposta mostra o tempo (curta, boa duração ou longa), o que a vaga pede que ela **cobriu** e os fatos das suas notas que **ficaram de fora**, com um comentário curto.

![Treinar: o retorno de uma resposta, com o tempo, o que ela cobriu e o que ficou de fora](img/treino.png)

O treino fica numa nota na pasta **Treino**, ao lado das reuniões no Obsidian. A base das respostas não lê essa pasta: o retorno da IA nunca vira fato seu. Enquanto o Arara ouve uma reunião, o treino fica desligado.

## 9. Durante a chamada

### Começar a ouvir

Na tela **Início**, clique em **Começar a ouvir** (ou aperte **Ctrl + Alt + L** em qualquer app). Escolha em **Traduzir para** o idioma das legendas.

![Início: começar a ouvir, a entrevista preparada e o que pede atenção](img/inicio.png)

O Arara também pode começar sozinho: em **Configurações › Encerrar reunião**, ligue **Avisar quando uma chamada começar**. Quando um app de reunião abrir o microfone, aparece um aviso; clicar nele começa a ouvir.

### A janela da chamada

Ela abre sozinha quando o Arara começa a ouvir:
- **no alto**, a última fala: o original e a tradução;
- **Sugestão**: quando a pessoa termina uma pergunta, aparece a resposta sugerida, com a pergunta em cima. **Sugerir de novo** (ou **F9**) pede outra;
- **Detalhes** mostra de onde saiu a sugestão;
- **Resumo** e **Transcrição**, embaixo, com tudo o que foi dito;
- **Roteiro**, também embaixo, quando há uma entrevista preparada em uso (veja abaixo);
- **Ligar microfone** inclui na transcrição quem está na mesma sala que você (reunião presencial ou híbrida);
- **Encerrar** termina e guarda a reunião.

![A janela da chamada: legenda, sugestão e transcrição](img/chamada.png)

O rodapé lembra: **a janela aparece quando você compartilha a tela**. Se for compartilhar, minimize-a (o traço no canto) ou esconda-a pelo ícone da bandeja.

A janela fica de pé, na borda direita da tela. Em **Configurações › Ao ouvir** dá para levá-la para a esquerda, deixá-la mais larga (de 400 a 640) e aumentar o texto da resposta.

### O Roteiro da vaga

Com uma entrevista preparada em uso (capítulo 8), a aba **Roteiro** lista, na ordem, os requisitos da vaga (com "forte" ou "parcial"), as perguntas prováveis, as lacunas e a empresa. Quando chega uma pergunta, o tópico dela fica em destaque, com o selo **agora**, e a lista rola até ele; o selo "Entrevista preparada", no alto, mostra **Agora:** e o nome do tópico. Clicar no selo abre o Roteiro.

![O Roteiro: o tópico da pergunta em destaque, com a resposta no idioma da chamada e em português](img/roteiro.png)

O tópico aberto mostra como as suas notas cobrem o requisito, o rascunho da pergunta ou o que estudar na lacuna. Clique em outro tópico para abri-lo; clique de novo para fechar. Na próxima pergunta, o tópico dela abre sozinho.

O Arara acha o tópico comparando as palavras da pergunta com as do Roteiro, no próprio PC: o Roteiro não vai para a IA na hora da sugestão.

### A resposta sugerida

Em **Configurações › Ao ouvir**:
- **Tamanho da resposta**: **Curta** (2 a 3 frases, o padrão) ou **Completa** (4 a 6 frases);
- **Idioma da resposta**: **Português** (o padrão), **Idioma da chamada** (a resposta já sai em inglês, por exemplo) ou **Os dois** (no idioma da chamada e, embaixo, em português, para conferir);
- **Interpretação contínua** (ligada por padrão): a sugestão aparece também quando a pessoa faz um pedido longo sem ponto de interrogação, como "fale de um projeto de que você se orgulha", logo que ela para de falar. Desligada, só uma pergunta ou o **F9** pedem sugestão.

Em qualquer escolha, a resposta usa só os fatos do seu perfil e das suas notas. Quando eles não cobrem a pergunta, a sugestão diz isso, como antes.

### O ícone da bandeja

Clique no ícone do Arara perto do relógio para:
- esconder ou mostrar a janela da chamada;
- encerrar;
- trocar o idioma das legendas;
- abrir o Arara ou sair.

![O painel do ícone, com a reunião em andamento](img/bandeja.png)

Com o botão direito no ícone, abre um menu com as mesmas ações, as Reuniões, as Configurações e o **Manual de uso**.

### Quando a reunião acaba

O Arara encerra sozinho quando o app da reunião larga o microfone, ou depois de um tempo sem ninguém falar. As duas opções ficam em **Configurações › Encerrar reunião**.

### Outras opções úteis

- **Configurações › Idioma e tema**: para qual idioma traduzir, o idioma do resumo, o idioma do app e o tema. O tema pode ser **Igual ao Windows**, **Claro** ou **Escuro**, e também fica no pé do menu à esquerda. Escolhido durante uma chamada, ele muda quando a chamada acaba.
- **Configurações › Lista de palavras**: nomes, siglas e termos técnicos que o Arara deve escrever do jeito certo.
- **Configurações › Ao ouvir**: a barra de legendas embaixo da tela, o tamanho do texto e o atalho de começar e parar; o lado e a largura da janela da chamada e o tamanho do texto da resposta; o tamanho e o idioma da resposta e a interpretação contínua.

## 10. Interpretação: falar no outro idioma

Com o VB-Cable ligado como no capítulo 6:
1. segure **Ctrl direito**;
2. fale em português;
3. solte. Cerca de 2 segundos depois, a chamada ouve a sua fala traduzida.

Enquanto você segura a tecla, a sua voz direta não passa para a chamada; só a tradução.

Enquanto você segura a tecla, a barra embaixo da tela mostra **Ouvindo · Solte para enviar**, e as barrinhas laranja sobem e descem com a sua voz. Se elas ficam paradas enquanto você fala, o microfone não está ouvindo você: confira **Meu microfone** em **Configurações › Interpretação**.

Em **Configurações › Interpretação** (tela no capítulo 6):
- **Segurar para falar**: **Alterar** troca a tecla;
- **Idioma que eu falo**: o idioma em que você fala segurando a tecla. "Seguir o sistema" usa o do Windows;
- **Idioma que as pessoas online ouvem**: "Idioma que eles falam" segue o idioma que o Arara ouviu na chamada; você também pode fixar um;
- **Voz que as pessoas online ouvem**: a voz da tradução. **Ouvir amostra** toca um exemplo;
- **Minha própria voz**: **Gravar** pede que você leia um texto em voz alta. Depois disso, a chamada ouve a tradução com a sua voz, cerca de 3 segundos depois. Essa opção usa o Ling (precisa da chave do Ling).

A voz traduzida é uma voz de IA. Avise as pessoas da chamada.

## 11. Reuniões e notas

Em **Reuniões** fica cada chamada que o Arara ouviu. A busca (**Ctrl + F**) procura em títulos, resumos e falas. O filtro **Entrevistas preparadas** mostra as preparações.

![Uma reunião guardada: a transcrição, original e tradução](img/reuniao.png)

Em cada reunião:
- o lápis ao lado do título troca o nome;
- **Resumo**, **Transcrição**, **Sem base** (as perguntas que as suas notas não cobriram) e **Painel**;
- **Gerar resumo** escreve o resumo de novo;
- **Exportar…** salva a reunião como arquivo;
- **Mostrar no Explorador de Arquivos** abre a pasta onde ela está;
- **Salvar áudio da reunião** grava o som das próximas reuniões (desligado por padrão).

### Salvar no Obsidian

Em **Configurações › Privacidade e inicialização › Salvar em pasta**, o Arara grava cada reunião em Markdown numa pasta que você escolhe (**Alterar…**). Se for uma pasta do seu cofre do Obsidian, as reuniões aparecem lá, com:
- a nota da reunião: transcrição, sugestões e as notas usadas em cada resposta;
- a nota **Perguntas sem base**: cada pergunta que ficou sem resposta nas suas notas. A resposta verdadeira você escreve no próprio Arara, na página **Estudar** (o botão **Abrir Estudar** fica ao lado dessa nota, nas Configurações), e o Arara a grava no Obsidian. Na próxima vez, a sugestão já usa o que você escreveu.

O Arara só grava no Obsidian: ele nunca abre o Obsidian.

### O Painel da reunião

A aba **Painel** mostra o que a reunião gastou e como cada parte respondeu:
- **Custo**: uma estimativa em dólar pela tabela de preços da OpenAI (a data da tabela aparece junto), com os minutos de fala ouvidos, o texto enviado e recebido e a voz. O valor cobrado de fato está na página de uso da sua conta. Ling e ElevenLabs ficam fora da conta, porque o preço deles depende do plano;
- **Tempo por etapa**: quantas vezes cada etapa rodou (ouvir, sugestões, voz, notas…), a média e a mais lenta;
- **Reserva**: se o serviço principal respondeu tudo ou quantas vezes a reserva respondeu;
- **O que foi para a IA**: o que vai sempre e, em cada sugestão, os trechos das suas notas que foram com ela, já sem senhas, CPF, telefones e chaves.

![Painel: o custo estimado da reunião e o tempo de cada etapa](img/painel.png)

Reuniões de antes do Painel mostram só um aviso.

### Estudar

A página **Estudar**, no menu à esquerda, junta as perguntas que ficaram sem base em todas as reuniões, a mais repetida primeiro, com quantas vezes e quando veio a última. A mesma pergunta aparece uma vez só, mesmo que tenha vindo em outro idioma ou com outras palavras. **Escrever a resposta** abre uma caixa no próprio Arara. Escreva a resposta verdadeira, só com fatos seus, e clique em **Salvar no Obsidian**: o Arara grava uma nota com a pergunta na pasta **Respostas** (ao lado das reuniões, no Obsidian), sem abrir o Obsidian. A resposta aparece no Arara, embaixo da pergunta, que passa a aparecer como **Respondida**; da próxima vez, a sugestão já sai dela. **Editar a resposta** abre a mesma caixa com o que já está escrito. **Ver na reunião** abre a reunião em que ela apareceu. Para escrever as respostas, escolha a pasta em **Configurações › Privacidade e inicialização › Salvar em pasta**.

![Estudar: uma pergunta ainda sem resposta e outra já respondida e salva no Obsidian](img/estudar.png)

## 12. Conexões

**Configurações › Conexões** confere as 8 ligações de que uma chamada precisa:
- **verde**: pronto;
- **amarelo**: funciona, mas pede atenção;
- **vermelho**: falta para a chamada.

![Conexões: as 8 ligações em verde](img/conexoes.png)

| Conexão | Em vermelho ou amarelo, o que fazer |
|---|---|
| **Ouvir e traduzir** | A chave do serviço falta, foi recusada ou está sem crédito. Abra **Serviço de IA** e cole ou verifique a chave. |
| **Som da chamada** | O som do PC está indo para o CABLE Input (você não ouve nada), o app da reunião toca no CABLE Input, ou não há alto-falante. Volte a saída para os seus fones ou a caixa (capítulo 13, "O som do PC sumiu") e clique em **Testar**. |
| **Sugestões de resposta** | Mesma coisa da primeira linha, para o serviço das sugestões. |
| **Base das respostas** | Não há `profile.md` nem notas no cofre. Crie o perfil ou escolha o cofre (capítulo 7). |
| **Seu microfone** | O microfone escolhido sumiu, o Windows bloqueou o acesso ao microfone, ou não há cancelamento de eco com a caixa de som. Escolha outro microfone, libere em **Configurações do Windows › Privacidade › Microfone**, ou use fones. |
| **Voz traduzida** | Amarelo: a Interpretação está desligada, ou a sua própria voz leva de 3 a 8 segundos para começar. Vermelho: o serviço de voz está sem chave (capítulo 5), ou você escolheu a sua voz e ainda não gravou (capítulo 10). |
| **Saída da voz** | O VB-Cable não está instalado, ou o app da reunião não está usando o CABLE Output como microfone. Veja o capítulo 6. |
| **Salvar no Obsidian** | Amarelo: **Salvar em pasta** está desligado. Vermelho: o Arara não consegue gravar na pasta escolhida. Escolha outra em **Privacidade e inicialização**. |

**Conferir de novo** refaz tudo. **Primeiros passos** abre de novo as telas do capítulo 4.

## 13. Problemas comuns

**A outra pessoa não me ouve.**
- No app da reunião, o microfone tem que ser **CABLE Output**.
- O Arara tem que estar aberto: é ele que passa a sua voz para o cabo.
- Confira em **Conexões** a linha **Saída da voz**.
- Se a linha da janela da chamada ficar vermelha com **Sua voz não chega à chamada**, ou se ao soltar a tecla aparecer **O microfone não mandou som**, o microfone parou de mandar som (é comum quando um fone Bluetooth cai). Reconecte o fone ou escolha outro em **Configurações › Interpretação › Meu microfone**.

**Eu não ouço a chamada.**
- O alto-falante do app da reunião está no **CABLE Input**. Troque pelos seus fones ou pela caixa.

**O som do PC sumiu depois de instalar o VB-Cable.**
- O Windows às vezes passa a saída de som para o CABLE Input. Em **Configurações › Interpretação**, o botão **Restaurar o som** devolve a saída para os seus fones ou a caixa. Também dá para trocar no ícone de som do Windows, perto do relógio.

**A outra pessoa ouve eco ou a própria voz.**
- Você está com caixa de som e o microfone sem cancelamento de eco. Use fones.

**O som do fone Bluetooth ficou ruim.**
- É o modo viva-voz do Bluetooth, que liga quando o microfone dele abre. Use outro microfone e deixe o fone só para ouvir (capítulo 6).

**A legenda não aparece.**
- Veja se o som da chamada está saindo no PC (a legenda vem do que o PC toca).
- Veja em **Conexões** as linhas **Ouvir e traduzir** e **Som da chamada**.

**A sugestão diz "fora do perfil" ou "sem base".**
- As suas notas não falam do assunto. A pergunta vai para a página **Estudar** e para **Perguntas sem base**: escreva a resposta e ela entra na próxima vez.

**O Windows avisou "O Windows protegeu o computador".**
- Clique em **Mais informações › Executar assim mesmo** (capítulo 3).

**O atalho Ctrl + Alt + L não funciona.**
- Outro programa já usa esse atalho. **Configurações › Ao ouvir** mostra o aviso.

**Preciso mandar um relato de problema.**
- Em **Configurações › Sobre**, **Abrir log** abre a pasta do arquivo de registro. Ele guarda tempos e estados, nunca o texto da reunião nem a chave.

![Sobre: a versão, o autor, o manual, o log, a licença e os agradecimentos](img/sobre.png)

## 14. Privacidade: o que sai do PC

**Fica no PC**, na pasta `%APPDATA%\Arara`: configurações, reuniões, transcrições, gravações (se você ligar), o perfil e a chave. A chave fica criptografada pelo próprio Windows, presa à sua conta.

**Sai do PC**, só para os serviços que você escolheu no capítulo 5:
- **para o serviço de ouvir**: o som da chamada, com a voz das outras pessoas, para virar texto e tradução;
- **para o serviço de sugestões**: a conversa, o seu perfil e os trechos das notas escolhidos para cada pergunta, já sem e-mails, telefones, CPF, CNPJ e chaves;
- **para o serviço de voz**: o texto da sua fala traduzida; com o Ling, também a gravação da sua voz, se você gravar;
- **na preparação da entrevista**: o nome da empresa e o texto da vaga, para a pesquisa e o mapa;
- **no treino**: a sua voz, para virar texto, e cada resposta com os requisitos da vaga e os trechos das suas notas, para o retorno.

Se você escolher uma reserva, ela recebe o mesmo quando o principal falha. A OpenAI fica nos EUA. O Ling e o DeepSeek são serviços chineses.

A **identificação de quem fala** (Falante 1, 2…) roda só neste PC.

![Privacidade e inicialização: o que fica e onde fica](img/privacidade.png)

Nesta página:
- **Identificação de quem fala**: liga ou desliga;
- **Salvar áudio da reunião**: grava o som, só neste PC;
- **Iniciar o Arara quando eu entrar** no Windows;
- **Pasta dos registros de reuniões**: onde ficam as reuniões (**Abrir pasta**);
- **Salvar em pasta**: a cópia em Markdown para o Obsidian (capítulo 11).

A voz e a fala das outras pessoas são dados pessoais. Avise quem está na chamada antes de ligar o Arara.

## 15. Desinstalar

1. Abra **Configurações do Windows › Aplicativos › Aplicativos instalados**, procure **Arara** e clique em **Desinstalar**. (Também dá para começar em **Configurações › Sobre › Desinstalar…**, no próprio Arara.)
2. Escolha se as reuniões ficam guardadas. Por padrão elas ficam, em `%APPDATA%\Arara`, para você ver se instalar de novo. Desmarque para apagar reuniões, configurações e a chave.
3. Se o Arara estiver ouvindo, ele salva a reunião antes de sair.

Para tirar o VB-Cable: abra `2 - Drivers\VB-Cable\pacote\VBCABLE_Setup_x64.exe` como administrador e clique em **Remove Driver**. Depois, no app da reunião, volte o microfone para o seu microfone de verdade.

## 16. Autor, licença e agradecimentos

O Arara foi desenvolvido por **Alberto Gabriel** ([github.com/AlbertoGRB](https://github.com/AlbertoGRB)).

**Licença.** O Arara tem licença fechada, a Licença do Arara:
- sem pedir, dá para ler o código;
- para instalar, rodar, copiar, modificar, distribuir ou usar partes dele, é preciso autorização por escrito do autor, pedida pelo GitHub ou por mensagem direta no Instagram (@iaexplicadaoficial);
- quem recebe autorização conta o que vai fazer e envia as mudanças que fizer no código. Gravações, transcrições, notas e chaves de quem usa nunca entram nisso.

**Agradecimentos.** Ao **wquguru**, por publicar o **Cicada** ([github.com/wquguru/cicada](https://github.com/wquguru/cicada)) como código aberto. O Arara é baseado nele: a captura do som do Windows, a legenda, a interpretação pelo VB-Cable, a identificação das vozes e boa parte da interface vêm do Cicada. Essas partes continuam sob a Licença Apache 2.0.

Os textos completos estão na pasta de instalação:
- `LICENSE.txt`: a Licença do Arara;
- `NOTICE.txt`: os créditos e os agradecimentos;
- `LICENSE-APACHE.txt`: a Licença Apache 2.0.

No app, **Configurações › Sobre** mostra o mesmo. **Ver a licença** e **Ver créditos** abrem os textos no Bloco de Notas.
