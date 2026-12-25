#!/bin/zsh
# Roda os testes do app (Swift), das mãos no Chrome e do yarn dev (Node).
set -e
cd "${0:a:h}"
log=$(mktemp)
swift test "$@" 2>&1 | tee "$log"
(( pipestatus[1] == 0 ))
# Se algo encerra o programa de teste no meio, ele sai com 0 mesmo assim. Só o resumo prova que foi até o fim.
started=$(grep -c "Test run started" "$log") passed=$(grep -c "Test run with .* passed" "$log")
(( started > 0 && started == passed )) || { echo "ERRO: $((started - passed)) grupo(s) de teste não chegaram ao fim."; exit 1 }
(cd chrome && node --test)
node --test dev.test.mjs
