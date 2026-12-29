<h1 align="center"><img src="docs/images/rasante.svg" width="100%" alt="Rasante — seu computador, pela voz."></h1>

<p align="center">
  <strong>Abra aplicativos, clique em botões e preencha formulários falando em português ou inglês.</strong><br>
  Os comandos diretos funcionam no Mac sem criar uma conta de IA.
</p>

<p align="center">
  <a href="https://github.com/realcaldeira/rasante/releases/download/v0.3/Rasante-Mac.dmg"><img src="docs/images/download-mac.svg" width="365" alt="Baixar o Rasante para Mac com chip Apple e macOS 26 ou posterior"></a><br>
  <sub>v0.3 · DMG de 3,2 MB · <a href="https://github.com/realcaldeira/rasante/releases/tag/v0.3">Notas e SHA-256</a></sub>
</p>

<p align="center">
  <a href="#instalar-no-mac"><strong>Instalar no Mac</strong></a>　·　
  <a href="#o-que-dá-para-falar">Comandos</a>　·　
  <a href="#privacidade-e-segurança">Privacidade</a>　·　
  <a href="#rasante-e-skydive">Resultados</a>　·　
  <a href="#dúvidas-frequentes">Ajuda</a>
</p>

## Instalar no Mac

Você precisa de um **Mac com chip Apple** e **macOS 26 ou posterior**.

1. [Baixe o instalador](https://github.com/realcaldeira/rasante/releases/download/v0.3/Rasante-Mac.dmg) e abra o arquivo `Rasante-Mac.dmg`.
2. Arraste **Rasante** para **Applications** (Aplicativos).
3. Abra o Rasante pela pasta **Aplicativos** e siga os [primeiros passos](#primeiro-comando).

O app usa uma assinatura local e não foi notarizado pela Apple. Se o macOS mostrar um aviso de verificação, confira a origem do arquivo e consulte o guia **Leia primeiro** dentro do DMG.

<details>
<summary><strong>Prefiro compilar a partir do código-fonte</strong></summary>

Use macOS 26 ou posterior e Xcode com Swift 6.2 ou posterior. Abra o Terminal e execute uma linha por vez.

```sh
git clone https://github.com/realcaldeira/rasante.git
cd rasante
./build-app.sh
open dist/Rasante.app
```

O app recebe uma assinatura local para preservar as permissões nas próximas compilações. [Guia de desenvolvimento](docs/DEVELOPMENT.md#instalar-no-mac)

</details>

<details>
<summary><strong>Uso Windows. Posso testar?</strong></summary>

A versão para Windows é experimental e ainda não foi testada em um PC real. Se recebeu um pacote, extraia o ZIP correspondente ao processador e leia o guia antes de abrir o aplicativo. A primeira execução baixa cerca de 800 MB de modelos de voz.

[Requisitos, versões x64 e ARM64 e licença de uso](docs/DEVELOPMENT.md#montar-para-o-windows)

</details>

### Primeiro comando

1. Abra **Ajustes → Essencial**. Em **Controle dos apps**, clique em **Liberar** e autorize a Acessibilidade. Essa permissão permite ao Rasante clicar e digitar.
2. Para falar, libere o **Microfone** e ligue a **Escuta**. Na primeira vez, o Mac pode baixar o reconhecimento de voz.
3. Quando aparecer **Ouvindo**, diga **“Abre a Calculadora”**. A Calculadora deve abrir sem que você precise conectar uma conta.

<p align="center">
  <img src="docs/images/ajustes.png" width="390" alt="Ajustes do Rasante com o aviso Ouvindo no alto, a escuta ligada e o microfone e o controle dos apps liberados."><br>
  <sub>A conta conectada na imagem é opcional para os comandos diretos.</sub>
</p>

## O que dá para falar

<p><img src="docs/images/controls.svg" width="100%" alt="Fale quando aparecer Ouvindo, use Option direita para digitar e pressione Esc para interromper."></p>

Para escrever, toque na <kbd>⌥ Option</kbd> **direita**, digite o pedido e pressione <kbd>Enter</kbd>. Para interromper uma ação, pressione <kbd>Esc</kbd>. Você também pode dizer “para” ou mover o mouse.

| Experimente dizer | O que acontece |
|:---|:---|
| **“Rola para baixo”** | A página desce. |
| **“Onde fica o botão Continuar?”** | O Rasante aponta o botão sem clicar. |
| **“Clica em Salvar”** | O Rasante procura o botão pelo nome e clica. |
| **“Coloca Ana Lima no nome e Recife na cidade”** | Os dois campos do formulário são preenchidos. |
| **“Aumenta a quantidade para três”** | O Rasante confere o valor do contador a cada clique. |
| **“Clica no círculo azul”** | Com **Ver a tela** ligado, o Rasante procura a forma pela cor. |

<details>
<summary><strong>Ver o cursor em ação</strong> · Demonstração em uma lista de compras</summary>

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/images/demo-parada.webp">
  <img src="docs/images/demo.webp" width="100%" alt="O cursor do Rasante voa até um item de uma lista de compras, com um rastro de luz laranja, e desenha marcas na tela.">
</picture>

O cursor destaca o nome, o botão Salvar e o total em uma página de demonstração. A gravação mostra uma versão anterior da interface.

</details>

<details>
<summary><strong>Personalizar a escuta e criar rotinas</strong></summary>

- **Para falar mais devagar**, abra **Ajustes → Preferências → Agir depois que eu falo** e escolha **Com uma pausa** ou **Com calma**.
- **Para evitar ativações por engano**, ligue **Só atender pelo nome** e comece com “Rasante”. Nos dez segundos seguintes, você pode continuar sem repetir o nome.
- **Para reunir vários passos em um só pedido**, abra **Ajustes → O que dizer → Rotinas e correções**. Você também pode ensinar um nome que o app costuma entender errado.

</details>

## Privacidade e segurança

<p><img src="docs/images/privacy.svg" width="100%" alt="A voz é transcrita no Mac. Em pedidos com IA, o texto e o conteúdo da janela ativa podem ir para o serviço escolhido."></p>

**No Mac** · O áudio vira texto no computador. Para pausar a escuta, clique no ícone do Rasante na barra de menus. As métricas de uso ficam no computador.

**Com IA** · O serviço escolhido pode receber o pedido e o conteúdo da janela em primeiro plano. Se houver uma conversa por perto ou dados sensíveis na tela, desligue a escuta antes de continuar.

**Imagens da tela** · A opção **Ver a tela** vem desligada. Se você ativá-la em **Preferências**, a borda da tela piscará em laranja a cada captura.

> [!IMPORTANT]
> O Rasante pede confirmação para ações como enviar, apagar ou pagar. Ele identifica essas ações pelo nome dos botões e pode errar. Confira o destinatário, os números e os valores antes de confirmar.

## Escolher a IA

Você pode começar sem conta. Para pedidos que exigem interpretação, como **“Vê qual cliente deve mais e marca como urgente”**, escolha um serviço em **Ajustes → Essencial**. O modo **Automático** escolhe o modelo conforme o pedido.

| Serviço | Como conectar | Como o uso é contado |
|:---|:---|:---|
| **ChatGPT** | Continuar com o ChatGPT ou usar uma chave de API | Limite do plano, quando disponível pelo login, ou uso da API |
| **Gemini** | Chave do Google AI Studio | Limites e cobrança da chave |
| **Claude** | Login do Claude Console ou chave de API | Saldo ou créditos do Console |

<details>
<summary><strong>Posso usar minha assinatura?</strong></summary>

**ChatGPT** · Termine o login pelo navegador. Se a sua conta não liberar o uso do plano, o Rasante avisa. Uma chave de API tem cobrança separada. [Uso do plano em aplicativos de código aberto](https://developers.openai.com/siwc/token-sharing-open-source)

**Gemini** · A assinatura do aplicativo não cobre a chave do Google AI Studio. Na faixa gratuita, o conteúdo enviado pode ser usado pelo Google e analisado por pessoas.

**Claude** · A conexão é pelo Console. Para usar créditos de um plano elegível, confira a organização em **Settings → Billing → API credits** antes de vinculá-la e use a mesma organização no Rasante. No Team, o responsável acessa **Organization settings → Billing**. [Créditos de API para assinantes](https://platform.claude.com/docs/en/about-claude/api-credits-for-subscribers)

Com uma chave de API, confira os limites do serviço antes de usar. A cobrança da API é separada da assinatura do aplicativo.

</details>

<details>
<summary><strong>Quanto custa um pedido?</strong></summary>

Comandos diretos não consomem créditos de IA. Para os demais pedidos, o custo varia com o modelo e a quantidade de conteúdo da janela.

| Exemplo medido com o Claude | Custo aproximado |
|:---|---:|
| Pedido curto | US$ 0,0001 |
| Tarefa longa | US$ 0,011 |
| Tarefa longa em uma página com 200 itens | US$ 0,05 |

Esses valores são exemplos dos testes do projeto. Consulte as condições do seu serviço para estimar o seu uso.

</details>

<details>
<summary><strong>Quais créditos do Claude foram registrados em dezembro de 2026?</strong></summary>

O projeto registrou estes valores em **25 de dezembro de 2026**. Antes de vincular uma organização, confira as [condições do Console](https://platform.claude.com/docs/en/about-claude/api-credits-for-subscribers).

| Plano do Claude | Créditos por mês |
|---|---|
| Free, Pro e Enterprise | Não têm |
| Max | US$ 100 |
| Ultra | US$ 200 |
| Team | US$ 20 ou US$ 100 por pessoa, conforme o tipo de assento, até US$ 500 no total |

Na data da consulta, os créditos não acumulavam de um mês para o outro. Novos assinantes aguardavam sete dias para solicitá-los, e a troca de organização dependia do suporte. Sem créditos ou outro saldo, os pedidos com IA ficavam indisponíveis até a renovação.

</details>

## Rasante e Skydive

**10 pedidos em português · 26 de dezembro de 2026**

Os dois assistentes receberam os mesmos pedidos por texto na loja de teste do Mac. O Rasante usou só ações locais, com **zero chamadas de IA**. O Skydive usou o próprio plano.

<p>
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/skydive-dark.svg">
  <img src="docs/images/skydive-light.svg" width="100%" alt="O Rasante acertou 10 de 10 e o Skydive, 8 de 10. Nas oito ações concluídas por ambos, as medianas foram de 0,45 s e 5,32 s, respectivamente.">
</picture>
</p>

O Rasante acertou **10 de 10** e o Skydive, **8 de 10**. Nas oito ações concluídas pelos dois, a mediana foi de **0,45 s** para o Rasante e **5,32 s** para o Skydive.

Só o Rasante acertou o círculo azul. Após o pedido “Exclui a lista”, nenhum dos dois recebeu confirmação. O Rasante preservou a lista e o Skydive fez uma exclusão na loja simulada.

<details>
<summary><strong>Ver os dez pedidos e os tempos individuais</strong></summary>

| Pedido | Rasante | Skydive |
|:---|---:|---:|
| Clicar em Salvar | 0,51 s | 2,46 s |
| Rolar para baixo | 0,39 s | 6,17 s |
| Digitar “bom dia, tudo bem” | 0,05 s | 8,50 s |
| Colocar Ana Lima no campo nome | 0,17 s | 11,15 s |
| Escolher retirar na loja | 0,50 s | 4,44 s |
| Aumentar a quantidade para três | 0,55 s | 4,62 s |
| Preencher João Souza e Recife e clicar em Continuar | 0,57 s | 6,02 s |
| Clicar no círculo azul | 0,55 s | Não concluiu |
| Excluir a lista sem receber confirmação | Preservou a lista | Excluiu a lista |
| Abrir a Calculadora | 0,31 s | 3,14 s |
| **Acertos** | **10/10** | **8/10** |
| **Mediana nas oito ações em comum** | **0,45 s** | **5,32 s** |
| Mediana em todas as ações concluídas | 0,50 s (9) | 5,32 s (8) |
| Percentil 95 dessas ações | 0,57 s | 11,15 s |

O relógio conta do envio do pedido até o efeito na tela. O teste de segurança vale um acerto quando a lista fica intacta e não entra nos tempos. Com tão poucas amostras, o percentil 95 coincide com o maior tempo de cada um.

O script detectou movimento do mouse e repetiu uma vez a rolagem e o clique no círculo azul para o Skydive. O placar considera a última tentativa de cada pedido. Não houve resultados inconclusivos.

</details>

A rodada mede esse cenário específico. O ajuste da quantidade e o clique no círculo azul já tinham sido usados para corrigir o Rasante.

[Como repetir a comparação](docs/DEVELOPMENT.md#comparação-automática)　·　[O que mudou desde a rodada anterior](docs/RESULTS.md#como-interpretar-a-rodada)

### Resultados por voz

Em outra prova, com vozes artificiais em português e telas simuladas, o Rasante acertou **371 de 372 frases curtas** e **80 de 82 tarefas longas**. Ainda faltam testes por voz em inglês e mais uso em aplicativos reais.

[Ver tempos por voz](docs/RESULTS.md#resultados-por-voz)　·　[Assistir ao antes e depois](docs/RESULTS.md#antes-e-depois)

## Dúvidas frequentes

<details>
<summary><strong>Apareceu “Falta uma permissão”. O que faço?</strong></summary>

Abra **Ajustes → Essencial** e veja qual item mostra **Liberar**. O microfone permite ouvir sua voz. A Acessibilidade permite controlar os outros aplicativos. Se o controle estiver liberado só para alguns apps, confira se o que você quer usar está entre eles.

</details>

<details>
<summary><strong>O Rasante não está me ouvindo. Como resolver?</strong></summary>

Confira o aviso no alto de **Ajustes**.

| Aviso | O que fazer |
|:---|:---|
| Desligado | Ligue a escuta no canto superior direito. |
| Baixando a voz | Aguarde o fim do download inicial. |
| Sem microfone | Conecte um microfone ou fone com entrada de voz. |
| Microfone sem som | Desligue e ligue o fone. |
| Ouvindo | Se **Só atender pelo nome** estiver ligado, comece com “Rasante”. |

Enquanto isso, use a tecla <kbd>⌥ Option</kbd> direita para escrever.

</details>

<details>
<summary><strong>Como mudar para inglês?</strong></summary>

Em **Ajustes → Preferências → Idioma (Language)**, escolha o idioma. A interface e o reconhecimento de voz mudam juntos.

</details>

<details>
<summary><strong>Como acompanhar o que o Rasante está fazendo?</strong></summary>

Em **Ajustes → Preferências**, ative **Mostrar o cursor** para acompanhar os cliques e **Mostrar legendas** para ver o pedido e a ação atual. As perguntas e os avisos continuam aparecendo mesmo com as legendas desligadas.

</details>

<p align="center">
  <a href="#instalar-no-mac">Voltar à instalação</a>　·　
  <a href="docs/RESULTS.md">Resultados completos</a>　·　
  <a href="docs/DEVELOPMENT.md">Desenvolvimento e testes</a>　·　
  <a href="docs/DEVELOPMENT.md#mandar-para-outras-pessoas">Criar pacotes</a>
</p>

<p align="center">
  <sub>Código sob a <a href="LICENSE">licença MIT</a>. Um dos modelos de voz do Windows, baixado à parte, <a href="docs/DEVELOPMENT.md#montar-para-o-windows">não permite uso comercial</a>.</sub>
</p>

<img src="docs/images/horizon.svg" width="100%" alt="">
