#!/bin/zsh
# Compara o Rasante e o Skydive neste Mac: as mesmas 10 frases, faladas por você, uma vez para cada um. Uma janela de teste
# marca o tempo. Leva uns 4 minutos e o resultado fica em ~/Library/Logs/Rasante/comparacao-<data>.txt.
# O que o Rasante entendeu durante a prova fica em ouvido-<número>.txt, na mesma pasta, e não sai deste Mac.
# O Rasante usa a IA em poucas frases (menos de 1 centavo de dólar). O Skydive gasta os minutos do seu plano.
# Só um deles: ./compare.sh rasante ou ./compare.sh skydive. Juntar várias rodadas num placar: ./compare.sh placar
cd "${0:A:h}"
if [[ $1 == --help ]]; then
  print 'Uso: ./compare.sh [rasante|skydive] [--benchmark | --long | --hard | --new | --reaction] [--auto | --text] [--sem-ia] [--round=1..5]'
  print 'Com --auto: a prova digita os pedidos sozinha nos dois, sem microfone. Não mexa no mouse nem no teclado até o fim.'
  print 'Com --sem-ia: o Rasante usa só ações locais, sem consultar contas ou modelos. O Skydive continua usando o plano dele.'
  print 'Sem --benchmark: 10 tarefas. Com --benchmark: 50 tarefas, cinco rodadas por assistente, usando voz ou --text. --round=N seleciona uma rodada.'
  print 'Com --long: 11 tarefas longas num escritório de teste. Com --hard: 9 difíceis. Com --new: 14 que nenhum dos dois viu antes, as mais justas. Com --reaction: um minuto clicando num alvo que muda de lugar. Podem ser somadas.'
  print 'A cada rodada a ordem dos dois se inverte. Nas longas, clique em “Ele parou” quando o assistente disser que terminou sem a prova encerrar.'
  print 'A prova usa a franquia de cada assistente. Encerre outras sessões e use a loja de teste.'
  print 'Placar: ./compare.sh placar [--rasante-usd=N] [--skydive-usd=N] com custos totais medidos para os arquivos somados.'
  exit 0
fi
app=$PWD/dist/Rasante.app
# Fora de Documentos: lá o macOS não deixa gravar a saída e se recusa a abrir o app (erro -10810).
results=~/Library/Logs/Rasante
mkdir -p $results
if [[ $1 == placar ]]; then
  shift
  exec $app/Contents/MacOS/Rasante --scoreboard $results/comparacao-*.txt "$@"
fi
stamp=$(date +%Y%m%d-%H%M%S)
result=$results/comparacao-$stamp.txt
# Com o Rasante aberto, os dois ouviriam a mesma frase.
wasOpen=$(pgrep -x Rasante)
pkill -x Rasante
: > "$result"
open -n --stdout "$result" --stderr "$result" "$app" --args --judge --films=$results/fotos-$stamp "$@" || exit 1
if [[ -n $wasOpen ]]; then
  ( for _ in {1..5400}; do grep -qx fim "$result" && break; sleep 1; done; sleep 6; open "$app" ) >/dev/null 2>&1 &!
fi
if (( $@[(Ie)--auto] )); then
  echo "Não mexa no mouse nem no teclado até aparecer “Comparação terminada”. Se o macOS pedir permissão, libere para o Rasante."
else
  echo "Vá para a janela “Loja de teste” e fique nela até aparecer “Comparação terminada”. O que o Rasante entender fica gravado só neste Mac."
fi
# Mostra as linhas novas a cada volta, até a última.
shown=0
for _ in {1..110}; do
  total=$(wc -l < "$result")
  (( total > shown )) && sed -n "$((shown + 1)),${total}p" "$result"
  shown=$total
  grep -qx fim "$result" && (( $(wc -l < "$result") == shown )) && exit 0
  sleep 1
done
if [[ -s $result ]]; then
  echo "A prova continua na tela. O resultado vai para $result"
else
  echo "A prova espera por você na janela “Loja de teste”. O resultado vai para $result"
fi
