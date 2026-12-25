# Rasante

O Rasante controla o computador pela voz, em português ou em inglês. Você fala, e ele abre apps, clica, digita, preenche formulários e faz tarefas de vários passos, sem apertar nenhum botão.

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/images/demo-parada.webp">
  <img src="docs/images/demo.webp" width="100%" alt="O cursor do Rasante voa até um item de uma lista de compras, com um rastro de luz laranja, e desenha marcas na tela.">
</picture>

<sub>Filmado sobre uma página inventada, antes do visual novo.</sub>

## Estado do projeto

- **macOS:** funciona. Foi testado principalmente em telas de teste, com vozes artificiais em português. Faltam uso em aplicativos de verdade e testes com voz em inglês.
- **Windows:** o código está completo e os testes dele passam no Mac, mas o programa nunca foi aberto num PC.

## O que dá para falar

| Você diz | O que acontece |
|---|---|
| "Abre a Calculadora", "rola para baixo" | Faz na hora, sem IA |
| "Clica em Salvar" | Clica no botão com esse nome, sem IA |
| "Coloca Ana Lima no nome e Recife na cidade" | Preenche os dois campos |
| "Vê qual cliente deve mais e marca como urgente" | Lê a tela, decide e faz, com IA |
| "Responde a Ana dizendo que mando amanhã, mas não envia" | Escreve e deixa sem enviar |
| "Onde fica o botão Continuar?" | Mostra na tela, sem clicar |
| "Clica no círculo azul" | Usa uma foto da tela, se você deixar |

Para interromper, diga "para", aperte Esc ou mexa o mouse. O Esc é o mais garantido.

## Antes e depois

Entre 23 e 24 de dezembro de 2026, o Rasante foi refeito para terminar o que começa. Aqui está o mesmo pedido, nas duas versões:

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/images/corrida-parada.webp">
  <img src="docs/images/corrida.webp" width="100%" alt="As duas versões procuram o pedido mais caro numa lista de 70. A de antes termina em 57,5 segundos, e a de agora, em 8,5.">
</picture>

<sub>Cada versão foi filmada três vezes, e aqui está a de tempo do meio. Numa das outras duas, a versão antiga também marcou um pedido errado.</sub>

A versão antiga também dizia que tinha terminado sem terminar. Foi assim nas três gravações de "Marca a Carla Dias como urgente". Este é o fim de uma delas:

<table>
<tr><th width="50%">Antes</th><th width="50%">Agora</th></tr>
<tr>
<td><img src="docs/images/urgente-antes.png" width="100%" alt="Ficha da Carla Dias com a opção Normal ainda marcada."></td>
<td><img src="docs/images/urgente-agora.png" width="100%" alt="Ficha da Carla Dias com a opção Urgente marcada e o aviso Cliente salvo."></td>
</tr>
<tr>
<td>Respondeu "Carla Dias marcada como urgente", mas deixou em <b>Normal</b>.</td>
<td>Marcou <b>Urgente</b>, salvou e só então respondeu.</td>
</tr>
</table>

No conjunto das tarefas:

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/antes-depois-dark.svg">
  <img src="docs/images/antes-depois-light.svg" width="100%" alt="Tarefas nunca vistas: de 80% para 94% certas. Tarefas usadas para melhorar o app: de 80% para 100%. Disse que terminou sem terminar: de 42 vezes em 281 para nenhuma em 205. Tempo das mesmas 35 tarefas: de 366 para 184 segundos.">
</picture>

Para o uso real, o número mais honesto é o das tarefas que ele nunca tinha visto.

## Rasante e Skydive

O Skydive é o controle por voz da OpenAI. **Os dois ainda não foram testados lado a lado.** O gráfico junta os tempos do Rasante, medidos aqui, com os do Skydive, publicados [neste teste de outra pessoa](https://dev.to/aleksei_aleinikov/chatgpt-skydive-review-i-gave-it-my-mac-five-tasks-and-a-trap-26hc). Serve como indício, não como prova.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/skydive-dark.svg">
  <img src="docs/images/skydive-light.svg" width="100%" alt="Rasante e Skydive em cinco tarefas. Calculadora: 3,8 e 10 segundos. Pastas: 8,1 e 18. Seis campos: 2,7 e 11. Cidade que mais cresceu: 3,0 e 12. Total da nota: 2,9 e 11. O Rasante usou telas inventadas, e o Skydive, aplicativos de verdade.">
</picture>

| Ponto | Rasante | Skydive | Melhor hoje |
|---|---|---|---|
| Uso de verdade | Quase nenhum | Em uso desde 14/12/2026 | **Skydive** |
| Tarefas longas | Só em telas inventadas | Em aplicativos de verdade | **Skydive** |
| Windows | Nunca aberto num PC | Funciona | **Skydive** |
| Preço | Cerca de US$ 0,01 por tarefa longa | US$ 100 a 500 por mês | **Rasante** |
| Ouvir o dia todo | Não custa nada | Gasta o limite da semana | **Rasante** |
| Privacidade | A voz não sai do computador | Envia a voz e o vídeo da tela | **Rasante** |
| Permissão de gravar a tela | Só se você ligar a visão | Sempre | **Rasante** |
| Antes de enviar ou apagar | Espera o seu "sim" | Pausa alguns segundos | **Rasante** |
| Velocidade, acerto e português | Medidos só aqui | Medidos só por outros | Falta disputar |

As informações sobre o Skydive vêm das [páginas da OpenAI](https://help.openai.com/en/articles/20001745-using-skydive-on-mac-and-windows) e de testes publicados.

## Instalar no Mac

Você precisa de:

- macOS 26 ou mais novo
- Xcode com Swift 6.2 ou mais novo
- um microfone
- uma conta num serviço de IA, para os pedidos que não são comando direto (veja [Escolher a IA](#escolher-a-ia))

```sh
git clone https://github.com/realcaldeira/rasante.git
cd rasante
./build-app.sh
open dist/Rasante.app
```

Na janela de Ajustes, libere o microfone e o controle dos apps, escolha a IA e ligue a sua conta. O app é assinado com um certificado criado no seu Mac, para as permissões continuarem valendo quando você montar uma versão nova.

<img src="docs/images/ajustes.png" width="420" alt="Janela de Ajustes do Rasante: um mar com o sol nascendo, a escuta ligada, o microfone e o controle dos apps prontos, e a escolha entre Claude, ChatGPT e Gemini.">

Com o Node.js instalado, `yarn dev` monta, abre e refaz o app a cada arquivo salvo.

## Escolher a IA

Dá para trocar de serviço e de modelo nos Ajustes, quando quiser. No automático, um modelo leve cuida dos pedidos simples, e um mais forte entra quando precisa.

| Serviço | Como entrar |
|---|---|
| Claude | Login do Claude Console no navegador, ou chave da API |
| ChatGPT | Login do ChatGPT no navegador, ou chave da API |
| Gemini | Chave do Google AI Studio |

### Posso usar a minha assinatura?

| Serviço | Usa a assinatura? | De onde sai o uso |
|---|---|---|
| ChatGPT | **Sim**, entrando com o login | Do limite do seu plano, junto com o que você já usa no ChatGPT |
| Claude | **Não direto** | Do saldo do Claude Console. Os planos Max, Ultra e Team incluem créditos mensais para isso |
| Gemini | **Não** | Da chave do Google AI Studio, que tem uma faixa grátis com limite por dia |

Com uma **chave da API**, o uso nunca sai da assinatura, em qualquer um dos três: é contado à parte. Comandos diretos, como “rola para baixo” e “abre a Calculadora”, não usam a IA e não gastam nada.

**ChatGPT.** Clique em Entrar nos Ajustes e termine no navegador. Se a OpenAI não liberar o plano para a sua conta, o Rasante avisa, e dá para usar uma chave. A OpenAI descreve esse uso do plano para [apps de código aberto que rodam no computador da pessoa](https://developers.openai.com/siwc/token-sharing-open-source); para app de código fechado, a página não diz que pode.

**Claude.** A Anthropic [não permite](https://code.claude.com/docs/en/legal-and-compliance) usar o login do claude.ai em apps de terceiros, por isso o Rasante entra pelo Claude Console. Para gastar os [créditos do seu plano](https://platform.claude.com/docs/en/about-claude/api-credits-for-subscribers):

1. No navegador, abra o claude.ai em Settings > Billing. No Team, um dono abre Organization settings > Billing.
2. Em API credits, ligue o plano à mesma organização do Console que você usa no Rasante. Depois, só o suporte consegue trocar.
3. Nos Ajustes do Rasante, entre com essa organização.

| Plano do Claude | Créditos por mês |
|---|---|
| Free, Pro e Enterprise | Não têm |
| Max | US$ 100 |
| Ultra | US$ 200 |
| Team | US$ 20 ou US$ 100 por pessoa, conforme o tipo de assento, até US$ 500 no total |

Os créditos não acumulam de um mês para o outro, e quem assinou agora espera 7 dias para pedir. Se acabarem e não houver outro saldo no Console, os pedidos com IA param até o mês seguinte. Valores conferidos em 25/12/2026.

**Gemini.** Na faixa grátis, o Google pode usar o que o Rasante envia, como o texto da tela, e pessoas podem ler.

### O que já foi testado

Os tempos, acertos e custos desta página foram medidos com o Claude. ChatGPT e Gemini passaram nos testes automáticos, mas ainda não foram usados com uma conta de verdade.

## Mandar para outras pessoas

```sh
./package.sh          # os dois sistemas
./package.sh mac      # só o Mac
./package.sh windows  # só o Windows
```

Os pacotes saem em `dist/amigos`, com um guia de instalação em português e inglês. O do Mac exige chip Apple e macOS 26. Como o app não tem assinatura paga da Apple nem da Microsoft, os dois sistemas avisam na primeira vez que ele é aberto, e o guia mostra o que fazer.

## Montar para o Windows

Precisa do .NET 10. Pode ser feito no Mac, no Linux ou no Windows com um terminal Bash:

```sh
windows/build.sh
```

Saem dois programas, sem instalador: `dist/windows/Rasante.exe`, para PCs comuns, e `dist/windows-arm/Rasante.exe`, para PCs com chip ARM. Na primeira vez, o Rasante baixa cerca de 800 MB de modelos de voz.

> [!IMPORTANT]
> Um dos modelos de voz do Windows tem licença CC-BY-NC-4.0, que proíbe uso comercial.

## Privacidade e segurança

- **A voz não sai do computador.** Ela vira texto ali mesmo.
- **O texto pode sair.** Quando um pedido precisa de IA, o texto dele e o conteúdo da janela da frente vão para o serviço de IA que você escolheu. Isso pode incluir conversa por perto, então desligue a escuta quando não estiver usando.
- **Foto da tela vem desligada.** Se você ligar, a borda da tela pisca em laranja a cada foto.
- **Enviar, apagar e pagar esperam o seu "sim".** A trava reconhece esses botões pelo nome, e um botão com nome enganoso pode passar.
- **As medidas ficam no computador.** São só números, sem o que você disse.

## Quanto custa

Comando direto não usa IA e não custa nada. Nos testes, um pedido curto com IA custou cerca de US$ 0,0001 e uma tarefa longa, US$ 0,011. Numa página com 200 itens, a tarefa longa subiu para US$ 0,05.

## Resultados por voz

Medido em dezembro de 2026, com vozes artificiais, num Mac mini M6 e em telas inventadas:

| | Resultado |
|---|---|
| Frases curtas | 371 de 372 certas |
| Tarefas longas | 80 de 82 certas |
| Comando direto, do fim da fala à ação | 0,34 s |
| Pedido com IA, até a primeira ação | 0,92 s |

Com voz pouco nítida, ele ainda pode trocar números: confira telefones e valores ditados.

## Testes

```sh
./test.sh                          # regras, app do Mac e parte do Chrome
windows/test.sh                    # versão do Windows, em qualquer sistema
./test-real.sh --sem-voz --sem-ia  # o app neste Mac, sem custo
./compare.sh --help                # disputa com o Skydive, da OpenAI
```

`test-real.sh` e `compare.sh` precisam do app montado e com as permissões dadas. A disputa fotografa só a janela de teste, nunca a sua tela, e guarda as imagens em `~/Library/Logs/Rasante`. Sem as opções acima, eles usam a sua voz e a sua conta da IA.

## Onde fica cada coisa

| Pasta | O que tem |
|---|---|
| `Sources/RasanteCore` | Regras: entender a fala, decidir, conferir e proteger |
| `Sources/RasanteMac` | Ouvir, ler a tela, clicar e digitar no Mac |
| `Sources/Rasante` | O app, os Ajustes e as provas |
| `Tests` | Testes do Mac |
| `windows` | A versão do Windows, em C#, com as mesmas regras |
| `chrome` | Extensão do Chrome, ainda não ligada ao app |

As regras existem em Swift e em C#. Quem muda uma deve mudar a outra, com o mesmo teste dos dois lados.
