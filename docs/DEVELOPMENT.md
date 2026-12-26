[← Voltar ao Rasante](../README.md)　·　[Resultados dos testes](RESULTS.md)

# Desenvolvimento e distribuição

[Mac](#instalar-no-mac)　·　[Windows](#montar-para-o-windows)　·　[Pacotes](#mandar-para-outras-pessoas)　·　[Testes](#testes)　·　[Arquitetura](#onde-fica-cada-coisa)

## Instalar no Mac

Use **macOS 26 ou posterior** e **Xcode com Swift 6.2 ou posterior**. No Terminal, baixe o código, monte o app e abra a versão local.

```sh
git clone https://github.com/realcaldeira/rasante.git
cd rasante
./build-app.sh
open dist/Rasante.app
```

O script cria um certificado de assinatura no próprio Mac para que as permissões continuem valendo entre compilações. [Configurar o primeiro comando](../README.md#primeiro-comando)

Para recompilar ao salvar arquivos, use `npm run dev` na raiz do repositório com o Node.js instalado.

## Montar para o Windows

A versão para Windows é experimental e ainda não foi testada em um PC real. Use o **.NET 10** e um terminal Bash no Mac, no Linux ou no Windows.

```sh
windows/build.sh
```

- **x64** · `dist/windows/Rasante.exe`
- **ARM64** · `dist/windows-arm/Rasante.exe`

Na primeira abertura, o aplicativo baixa cerca de 800 MB de modelos de voz.

> [!IMPORTANT]
> Um dos modelos de voz do Windows usa a licença CC-BY-NC-4.0, que proíbe uso comercial.

## Mandar para outras pessoas

No Mac, escolha um dos comandos abaixo. Para gerar os dois pacotes, instale também os requisitos da versão para Windows.

| Comando | Arquivos em `dist/amigos` |
|:---|:---|
| `./package.sh mac` | `Rasante-Mac.dmg` para Mac com chip Apple e macOS 26 ou posterior |
| `./package.sh windows` | `Rasante-Windows.zip` e `Rasante-Windows-ARM.zip` |
| `./package.sh` | Todos os anteriores |

Os pacotes incluem o [guia de instalação](../guide/guia.html) em português e inglês. Avise quem receber que o sistema pode exibir uma advertência na primeira abertura. A assinatura local do Mac não equivale à verificação de distribuição da Apple.

## Testes

Execute os comandos na raiz do repositório. O teste do aplicativo exige que ele já esteja compilado e com as permissões liberadas.

| Comando | O que verifica |
|:---|:---|
| `./test.sh` | Swift, integração com o Chrome e script de desenvolvimento |
| `windows/test.sh` | Regras da versão para Windows |
| `./test-real.sh --sem-voz --sem-ia` | Interação do app com o navegador no Mac |
| `./compare.sh --help` | Exibe os modos de comparação disponíveis |

### Comparação automática

Com o Rasante compilado e o Skydive instalado e conectado, execute no Mac.

```sh
./compare.sh --auto --sem-ia
```

O script digita os pedidos na loja de teste. Deixe o mouse e o teclado livres até aparecer **Comparação terminada**. A opção `--sem-ia` vale só para o Rasante. O Skydive usa o próprio plano.

O placar e as imagens da janela de teste ficam em `~/Library/Logs/Rasante`. [Ver resultados por pedido e critérios de medição](RESULTS.md#os-dez-pedidos)

## Onde fica cada coisa

| Pasta | Responsabilidade |
|:---|:---|
| [RasanteCore](../Sources/RasanteCore/) | Interpretação, decisão, verificação e segurança |
| [RasanteMac](../Sources/RasanteMac/) | Voz, leitura da tela, cliques e digitação no Mac |
| [Rasante](../Sources/Rasante/) | Interface, ajustes e cenários de teste |
| [Tests](../Tests/) | Testes em Swift |
| [windows](../windows/) | Aplicativo e regras em C# |
| [chrome](../chrome/) | Extensão do Chrome, ainda sem ligação com o aplicativo |

Ao mudar uma regra compartilhada, atualize as versões em Swift e C# e cubra o mesmo comportamento com testes nos dois sistemas.

---

[Voltar ao Rasante](../README.md)　·　[Ver resultados](RESULTS.md)
