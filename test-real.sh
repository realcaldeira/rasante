#!/bin/zsh
# Testa o Rasante de verdade neste Mac: permissões, microfone, sua voz, o navegador e a IA. Leva cerca de um minuto, e no
# fim o app fica aberto, ouvindo. O resultado também fica em ~/Library/Logs/Rasante/teste-real.txt.
# A IA recebe 9 pedidos pequenos pela sua conta (menos de 1 centavo de dólar). Para pular: ./test-real.sh --sem-ia
# Só o navegador, sem falar nada: ./test-real.sh --sem-voz --sem-ia
cd "${0:A:h}"
# Fora de Documentos: lá o macOS não deixa gravar a saída e se recusa a abrir o app (erro -10810).
results=~/Library/Logs/Rasante
mkdir -p $results
result=$results/teste-real.txt
# Duas cópias abertas ouviriam a mesma frase.
pkill -x Rasante
: > "$result"
open -n --stdout "$result" --stderr "$result" "$PWD/dist/Rasante.app" --args --check "$@" || exit 1
# Mostra as linhas novas a cada volta, até a última.
shown=0
for _ in {1..110}; do
  total=$(wc -l < "$result")
  (( total > shown )) && sed -n "$((shown + 1)),${total}p" "$result"
  shown=$total
  grep -qx fim "$result" && (( $(wc -l < "$result") == shown )) && exit 0
  sleep 1
done
echo "O teste continua sozinho. O resto do resultado vai para $result"
