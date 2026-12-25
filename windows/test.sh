#!/bin/bash
# Todos os testes da versão do Windows, neste computador mesmo (Mac, Linux ou Windows). Precisa do .NET 10.
cd "$(dirname "$0")" || exit 1
dotnet=${DOTNET:-dotnet}; out=${OUT:-$PWD/.build}
command -v "$dotnet" > /dev/null || { echo "Falta o .NET 10: https://dotnet.microsoft.com/download"; exit 1; }

check() { # cada parte monta na sua pasta, para rodarem ao mesmo tempo
  "$dotnet" build "$1/$1.csproj" --artifacts-path "$out/$1" -v quiet --nologo && "$dotnet" "$out/$1/bin/$1/debug/$1.dll"
}
jobs=()
for part in Rasante.Core.Tests Rasante.App.Checks Rasante.Hands.Checks; do
  check "$part" > "${TMPDIR:-/tmp}/$part.log" 2>&1 & jobs+=($!)
done
"$dotnet" build Rasante.App/Rasante.App.csproj --artifacts-path "$out/Rasante.App" -v quiet --nologo > "${TMPDIR:-/tmp}/Rasante.App.log" 2>&1 & jobs+=($!)
failed=0
for part in Rasante.Core.Tests Rasante.App.Checks Rasante.Hands.Checks Rasante.App; do
  if wait "${jobs[0]}"; then echo "ok      $part"; else failed=1; echo "FALHOU  $part"; tail -30 "${TMPDIR:-/tmp}/$part.log"; fi
  jobs=("${jobs[@]:1}")
done
exit $failed
