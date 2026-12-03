# Mudanças

Uma seção por versão, a mais nova primeiro.

## Próxima versão (ainda não lançada)

- Licença: a autorização também pode ser pedida por mensagem direta no Instagram (@iaexplicadaoficial), além do GitHub. O README e o manual dizem o mesmo.
- Roteiro da vaga na janela da chamada: com uma entrevista preparada em uso, a aba **Roteiro** lista os requisitos, as perguntas prováveis, as lacunas e a empresa, e o tópico da última pergunta fica em destaque ("agora"), com a lista rolando até ele. O selo "Entrevista preparada" mostra o tópico e abre o Roteiro. O tópico é achado no próprio PC, pelas palavras da pergunta.
- Janela da chamada configurável em **Configurações › Ao ouvir**: na borda direita ou esquerda, de 400 a 640 de largura, e o tamanho do texto da resposta.
- Resposta curta por padrão (2 a 3 frases), ou completa (4 a 6), em português, no idioma da chamada ou nos dois. Em qualquer escolha, só com os fatos do perfil e das notas.
- Interpretação contínua (ligada por padrão): um pedido longo sem ponto de interrogação, como "fale de um projeto seu", também recebe sugestão quando a pessoa para de falar.

## 0.1.0 (03/12/2026)

Primeira versão do Arara, feita sobre o Cicada v1.10.1 (veja [Agradecimentos](README.md#agradecimentos)).

**Ouvir e falar**
- Legenda em português de qualquer chamada, com o idioma descoberto sozinho e a troca de idioma no meio da conversa.
- A sua fala traduzida em voz, pelo microfone virtual (VB-Cable), em headset, fone Bluetooth, microfone de mesa ou notebook.
- Voz pela OpenAI ou pela ElevenLabs.
- Os apps de chamada reconhecidos (Meet, Zoom, Teams, Discord, WhatsApp e outros), a linha da chamada e o fim da gravação quando o app larga o microfone.
- Aviso quando o microfone para de mandar som: na linha da chamada, enquanto a sua voz passa pelo VB-Cable, e ao soltar a tecla de falar.
- Barrinhas que sobem e descem com a sua voz enquanto você segura a tecla de falar, e ficam paradas quando o microfone não ouve nada.

**Sugestão de resposta**
- Resposta montada com o seu perfil e as suas notas do Obsidian, marcada como "fora do perfil" quando as notas não cobrem a pergunta.
- Preparação de entrevista: pesquisa da empresa com as fontes, mapa da vaga, perguntas prováveis e lacunas.
- A chamada inteira registrada no Obsidian, com a nota de lacunas para estudar.
- Modo treino: o app lê em voz alta as perguntas da preparação (em português ou no idioma da entrevista), grava a sua resposta e mostra o tempo, os requisitos que ela cobriu e os fatos das suas notas que ficaram de fora. O treino vira uma nota no Obsidian.
- Página Estudar: as perguntas sem base de todas as chamadas, a mais repetida primeiro, com a resposta escrita no próprio app e gravada numa nota no Obsidian. O que você escreve entra na base da próxima sugestão. A mesma pergunta, em outro idioma ou com outras palavras, aparece uma vez só.

**Quem fala**
- O nome de quem fala, tirado da apresentação, da lista de participantes e das legendas do Meet, Teams e Zoom.
- Um pedido adiado ("pode responder depois", "só um minuto", "we'll come back to you") não conta como a vez da pessoa chamada pelo nome.

**Privacidade**
- Antes de ir para o serviço de sugestões, o texto perde e-mails, telefones, CPF, CNPJ, chaves de API e senhas.
- A senha sai em qualquer forma: depois de dois-pontos ou de um verbo ("a senha é…"), numa tabela, num XML e em outros idiomas, inclusive chinês, japonês e coreano.

**Serviços de IA**
- Principal e reserva para cada função (ouvir, sugerir e falar), com a OpenAI no topo.
- Primeiros passos com todas as chaves, verificadas na hora.
- Painel da reunião: minutos ouvidos, texto e voz, custo estimado pela tabela da OpenAI, tempo de cada etapa, quantas vezes a reserva respondeu e os trechos das notas que foram em cada sugestão.

**Interface**
- Interface nova, em português, com tema claro e escuro.
- Manual de uso dentro do app e pasta de instalação com o VB-Cable.
- Licença do Arara, com o autor e os agradecimentos na tela Sobre.

**Desenvolvimento**
- CI no GitHub: build e testes a cada push na `main` e a cada pull request.
- Versão publicada pelo GitHub: uma tag `vX.Y.Z` roda os testes, monta a pasta de instalação de cada arquitetura e publica na página de versões.
