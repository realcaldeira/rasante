# Rasante

O Rasante controla o computador pela voz, em português. Você fala, e ele abre apps, clica, digita, preenche formulários e faz tarefas de vários passos, sem apertar nenhum botão.

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="docs/images/demo-parada.webp">
  <img src="docs/images/demo.webp" width="100%" alt="O cursor do Rasante voa até um item de uma lista de compras, com um rastro de luz laranja, e desenha marcas na tela.">
</picture>

<sub>Filmado sobre uma página inventada.</sub>

## Estado do projeto

- **macOS:** funciona. Foi testado principalmente em telas de teste, com vozes artificiais. Falta uso em aplicativos de verdade.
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

## Instalar no Mac

Você precisa de:

- macOS 26 ou mais novo
- Xcode com Swift 6.2 ou mais novo
- um microfone
- uma conta no [Claude Console](https://platform.claude.com), com créditos, para os pedidos que usam IA

```sh
git clone https://github.com/realcaldeira/rasante.git
cd rasante
./build-app.sh
open dist/Rasante.app
```

Na janela de Ajustes, libere o microfone e o controle dos apps, e clique em **Entrar** para ligar a conta da IA. O app é assinado com um certificado criado no seu Mac, para as permissões continuarem valendo quando você montar uma versão nova.

<img src="docs/images/ajustes.png" width="420" alt="Janela de Ajustes do Rasante, com a escuta ligada, o microfone, o controle dos apps e a conta da IA prontos.">

Com o Node.js instalado, `yarn dev` monta, abre e refaz o app a cada arquivo salvo.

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
- **O texto pode sair.** Quando um pedido precisa de IA, o texto dele e o conteúdo da janela da frente vão para a API da Anthropic. Isso pode incluir conversa por perto, então desligue a escuta quando não estiver usando.
- **Foto da tela vem desligada.** Se você ligar, a borda da tela pisca em laranja a cada foto.
- **Enviar, apagar e pagar esperam o seu "sim".** A trava reconhece esses botões pelo nome, e um botão com nome enganoso pode passar.
- **As medidas ficam no computador.** São só números, sem o que você disse.

## Quanto custa

Comando direto não usa IA e não custa nada. Nos testes, um pedido curto com IA custou cerca de US$ 0,0001 e uma tarefa longa, US$ 0,011. Numa página com 200 itens, a tarefa longa subiu para US$ 0,05.

## O que os testes mostram

Medido em dezembro de 2026, num Mac mini M6, em telas inventadas:

| | Resultado |
|---|---|
| Tarefas longas que ele nunca tinha visto | 198 de 210 certas (94%) |
| Tarefas longas usadas para melhorar o app | 205 de 205 certas |
| Tarefas longas por voz artificial | 80 de 82 certas |
| Frases curtas por voz artificial | 371 de 372 certas |
| Comando direto, do fim da fala à ação | 0,34 s |
| Pedido com IA, até a primeira ação | 0,92 s |

Para o uso real, o número mais honesto é o primeiro. Com voz pouco nítida, ele ainda pode trocar números: confira telefones e valores ditados.

## Testes

```sh
./test.sh                          # regras, app do Mac e parte do Chrome
windows/test.sh                    # versão do Windows, em qualquer sistema
./test-real.sh --sem-voz --sem-ia  # o app neste Mac, sem custo
./compare.sh --help                # disputa com o Skydive, da OpenAI
```

`test-real.sh` e `compare.sh` precisam do app montado e com as permissões dadas. Sem as opções acima, eles usam a sua voz e a sua conta da IA.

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
