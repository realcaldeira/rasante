#!/bin/zsh
set -euo pipefail
cd "${0:A:h}"
out=dist/amigos
mkdir -p $out

mac() {
  ./build-app.sh > /dev/null
  local stage=$(mktemp -d)
  chmod 755 $stage
  ditto dist/Rasante.app $stage/Rasante.app
  ln -s /Applications $stage/Applications
  cp guide/guia.html "$stage/Leia primeiro - Read first.html"
  hdiutil create -volname Rasante -srcfolder $stage -fs APFS -format ULFO -ov $out/Rasante-Mac.dmg > /dev/null
  echo "pronto: $out/Rasante-Mac.dmg"
}

windows() {
  windows/build.sh > /dev/null
  for kind name in windows Rasante-Windows windows-arm Rasante-Windows-ARM; do
    local stage=$(mktemp -d)
    cp dist/$kind/Rasante.exe $stage/Rasante.exe
    cp guide/guia.html "$stage/Leia primeiro - Read first.html"
    ditto -c -k --norsrc $stage $stage.zip
    mv -f $stage.zip $out/$name.zip
    echo "pronto: $out/$name.zip"
  done
}

case ${1:-all} in
  mac) mac ;;
  windows) windows ;;
  *) mac & one=$!; windows & two=$!; wait $one; wait $two ;;
esac
