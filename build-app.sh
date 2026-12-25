#!/bin/zsh
# Monta dist/Rasante.app, sempre com a mesma assinatura: as permissões que você já deu continuam valendo.
set -e
cd "${0:A:h}"
swift build -c release
# A versão nova só entra em dist depois de assinada: sem a assinatura fixa, o macOS pediria todas as permissões de novo.
new=.build/Rasante.app
mkdir -p $new/Contents/MacOS $new/Contents/Resources
cp icon/Rasante.icns $new/Contents/Resources/Rasante.icns
strip -S -o $new/Contents/MacOS/Rasante .build/release/Rasante
cat > $new/Contents/Info.plist <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleIdentifier</key><string>local.rasante</string>
  <key>CFBundleName</key><string>Rasante</string>
  <key>CFBundleExecutable</key><string>Rasante</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>0.3</string>
  <key>CFBundleDevelopmentRegion</key><string>pt-BR</string>
  <key>CFBundleLocalizations</key><array><string>pt-BR</string><string>en</string></array>
  <key>LSMinimumSystemVersion</key><string>26.0</string>
  <key>CFBundleIconFile</key><string>Rasante</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.productivity</string>
  <key>NSMicrophoneUsageDescription</key><string>O Rasante ouve você enquanto o microfone está ligado no topo da tela. O áudio não sai do Mac.</string>
  <key>NSSpeechRecognitionUsageDescription</key><string>O Rasante transforma sua fala em texto dentro do Mac.</string>
</dict></plist>
PLIST
for pair in "pt-BR|O Rasante ouve você enquanto o microfone está ligado no topo da tela. O áudio não sai do Mac.|O Rasante transforma sua fala em texto dentro do Mac." "en|Rasante listens while the microphone is on at the top of the screen. The audio never leaves your Mac.|Rasante turns your speech into text on your Mac."; do
  parts=("${(@s:|:)pair}")
  mkdir -p $new/Contents/Resources/$parts[1].lproj
  print -r -- "\"NSMicrophoneUsageDescription\" = \"$parts[2]\";
\"NSSpeechRecognitionUsageDescription\" = \"$parts[3]\";" > $new/Contents/Resources/$parts[1].lproj/InfoPlist.strings
done
./sign-app.sh $new
# A versão antiga sai do caminho inteira, para não derrubar o app se ele estiver aberto.
mkdir -p dist/Rasante.app
[[ ! -e dist/Rasante.app/Contents ]] || mv dist/Rasante.app/Contents "$(mktemp -d)"
mv $new/Contents dist/Rasante.app/Contents
echo "pronto: ${PWD}/dist/Rasante.app"
