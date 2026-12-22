#!/bin/sh
# Docker kurulumu için .env dosyasını rastgele şifrelerle üretir. Şifreler ekrana yazılmaz.
# Kullanım: sh tools/create-env.sh [alan-adi]   (alan adı verilmezse localhost)
set -eu
cd "$(dirname "$0")/.."

if [ -e .env ]; then
  echo ".env zaten var, dokunulmadı. (Veritabanı eski şifreyle kurulduğu için silip yeniden üretmeyin.)" >&2
  exit 1
fi

# 32 karakter, harf + rakam. Sondaki "aA1" şifre kuralını (küçük, büyük, rakam) her durumda sağlar.
secret() {
  value=$(head -c 512 /dev/urandom | LC_ALL=C tr -dc 'A-Za-z0-9' | cut -c1-29)
  [ "${#value}" -eq 29 ] || { echo "Rastgele şifre üretilemedi." >&2; exit 1; }
  printf '%saA1' "$value"
}

# Adres verilmezse site ağa hiç açılmaz, sadece bu bilgisayardan girilir.
if [ -n "${1:-}" ]; then bind=0.0.0.0; else bind=127.0.0.1; fi
umask 077 # dosyayı sadece sahibi okuyabilsin
db=$(secret); root=$(secret); admin=$(secret); operator=$(secret); test=$(secret)
cat > .env <<EOF
SITE_ADDRESS=${1:-localhost}
BIND_ADDRESS=$bind
DB_PASSWORD=$db
DB_ROOT_PASSWORD=$root
SEED_ADMIN_PASSWORD=$admin
SEED_OPERATOR_PASSWORD=$operator
SEED_TEST_USER_PASSWORD=$test
SEED_FILL_HISTORY=true
EOF
echo ".env hazır. İlk yönetici: yonetici, şifresi .env içinde SEED_ADMIN_PASSWORD."
