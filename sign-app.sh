#!/bin/zsh
# Assina o app com um certificado criado uma única vez neste Mac: ./sign-app.sh caminho/do/App.app
# O macOS guarda as permissões pelo certificado. Enquanto ele for o mesmo, uma versão nova não pede nada de novo.
# Ele fica num chaveiro só do Rasante; o seu chaveiro de login não é tocado. Quem copiar essa pasta consegue assinar
# um app com a mesma identidade, então ela só abre para o seu usuário.
set -euo pipefail
umask 077
app=$1
store="$HOME/Library/Application Support/Rasante/assinatura"
keychain="$store/rasante.keychain-db"
openssl=/usr/bin/openssl

mkdir -p "$store"
chmod 700 "$store"
[[ -s "$store/senha" ]] || $openssl rand -hex 24 > "$store/senha"
password=$(<"$store/senha")
[[ -e "$keychain" ]] || security create-keychain -p "$password" "$keychain"
security set-keychain-settings "$keychain"
security unlock-keychain -p "$password" "$keychain"

identity() { security find-identity -p codesigning "$keychain" | grep -oE '[0-9A-F]{40}' | head -1 || true }

if [[ -z "$(identity)" ]]; then
  work=$(mktemp -d)
  trap 'rm -rf "$work"' EXIT
  cat > "$work/cert.conf" <<'CONF'
[req]
distinguished_name = name
x509_extensions = usage
prompt = no
[name]
CN = Rasante (assinatura local)
[usage]
basicConstraints = critical, CA:false
keyUsage = critical, digitalSignature
extendedKeyUsage = critical, codeSigning
CONF
  $openssl req -x509 -newkey rsa:2048 -nodes -sha256 -days 3650 -config "$work/cert.conf" -keyout "$work/key.pem" -out "$work/cert.pem" 2>/dev/null
  $openssl pkcs12 -export -inkey "$work/key.pem" -in "$work/cert.pem" -out "$work/id.p12" -passout "pass:$password" -name Rasante
  security import "$work/id.p12" -k "$keychain" -P "$password" -T /usr/bin/codesign > /dev/null
  security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" > /dev/null
  echo "assinatura criada em $store"
fi

# Sem código de terceiros carregado dentro do app, que vai ter controle do Mac. O microfone precisa ser declarado.
codesign --force --options runtime --entitlements "${0:A:h}/Rasante.entitlements" --keychain "$keychain" --sign "$(identity)" "$app"
codesign --verify --strict "$app"
# Uma assinatura sem certificado muda a cada versão, e o macOS voltaria a pedir tudo.
rule=$(codesign --display --requirements - "$app" 2>/dev/null)
[[ "$rule" == *"certificate leaf"* ]] || { echo "a assinatura não ficou fixa: $rule" >&2; exit 1 }
echo "$rule"
