#!/bin/bash
# Gera dist/windows/Rasante.exe (PC comum) e dist/windows-arm/Rasante.exe (PC com chip ARM), já com o .NET dentro.
cd "$(dirname "$0")" || exit 1
dotnet=${DOTNET:-dotnet}; out=${OUT:-$PWD/.build}
command -v "$dotnet" > /dev/null || { echo "Falta o .NET 10: https://dotnet.microsoft.com/download"; exit 1; }

pack() { # <processador> <pasta>
  "$dotnet" publish Rasante.App/Rasante.App.csproj -c Release -r "win-$1" --artifacts-path "$out/pacote-$1" -v quiet --nologo || return 1
  mkdir -p "../dist/$2" && cp "$out/pacote-$1/publish/Rasante.App/release_win-$1/Rasante.exe" "../dist/$2/Rasante.exe" && echo "pronto: dist/$2/Rasante.exe"
}
pack x64 windows & x64=$!
pack arm64 windows-arm & arm=$!
wait $x64; one=$?; wait $arm && exit $one
