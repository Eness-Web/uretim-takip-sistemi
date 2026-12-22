#!/bin/bash
# Çalışan Docker paketini dener: giriş, panel, Excel, yetkisiz erişim, yeniden başlatmada oturumun korunması.
set -euo pipefail
cd "$(dirname "$0")/.."
base=https://localhost
jar=$(mktemp); body=$(mktemp)
trap 'rm -f "$jar" "$body"' EXIT
# -k: localhost sertifikası Caddy'nin yerel sertifikasıdır
req() { curl -sk -b "$jar" -c "$jar" -o "$body" -w '%{http_code}' "$@"; }
check() { if [ "$2" = "$3" ]; then echo "OK   $1"; else echo "HATA $1: beklenen $3, gelen $2"; exit 1; fi; }
password=$(grep '^SEED_ADMIN_PASSWORD=' .env | cut -d= -f2-)
export_url="$base/reports/export?kind=Overview&from=$(date -d '-10 days' +%F)&to=$(date -d '-1 day' +%F)"

check "http, https'e yönlenir" "$(curl -s -o /dev/null -w '%{http_code}' http://localhost/)" 308
check "site adı göndermeyen bağlantı (IP ile giriş)" "$(curl -sk -o /dev/null -w '%{http_code}' -H 'Host: localhost' https://127.0.0.1/Account/Login)" 200
check "girişsiz rapor kapalı" "$(req "$export_url")" 302
check "giriş sayfası" "$(req "$base/Account/Login")" 200
token=$(grep -oP 'name="__RequestVerificationToken" value="\K[^"]+' "$body" | head -1)
check "başka siteye gömülemez" "$(curl -skI "$base/Account/Login" | tr -d '\r' | grep -ic '^x-frame-options: DENY$')" 1
check "yönetici girişi" "$(req "$base/Account/Login" --data-urlencode "_handler=login" --data-urlencode "__RequestVerificationToken=$token" \
  --data-urlencode "Input.UserName=yonetici" --data-urlencode "Input.Password=$password")" 302
check "ana sayfa" "$(req "$base/")" 200
grep -q "Makine 1" "$body" && echo "OK   makineler görünüyor" || { echo "HATA makineler görünmüyor"; exit 1; }
check "yönetim merkezi" "$(req "$base/management")" 200
check "stil dosyası" "$(req "$base/tailwind.css")" 200
check "blazor betiği" "$(req "$base/_framework/blazor.web.js")" 200
check "Excel indirme" "$(req "$export_url")" 200
check "Excel dosya imzası" "$(head -c 2 "$body")" PK
# docs/YAYIN.md içindeki yedek komutu
docker compose exec -T db sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysqldump -u root --single-transaction mes' > "$body"
check "yedek alınıyor" "$(grep -c 'CREATE TABLE .Users.' "$body")" 1
docker compose restart app >/dev/null 2>&1
docker compose up -d --wait >/dev/null 2>&1
check "yeniden başlatınca oturum sürüyor" "$(req "$export_url")" 200
echo "Hepsi geçti."
