# Yayına alma (Docker)

Paket üç parçadan oluşur: `web` (Caddy, HTTPS), `app` (uygulama), `db` (MySQL 8.4). Veritabanı dışarıya kapalıdır.

## Kurulum (Linux sunucu, Docker kurulu)
1. Repoyu sunucuya al.
2. `sh tools/create-env.sh demo.example.com` → rastgele şifrelerle `.env` oluşur (alan adı yoksa boş bırak: `localhost`).
3. Alan adının DNS kaydını sunucuya yönlendir; 80 ve 443 portlarını aç.
4. `docker compose up -d --build` → tablolar ve sahte veriler ilk açılışta kendiliğinden kurulur.
5. `yonetici@example.com` ile gir (şifre `.env` → `SEED_ADMIN_PASSWORD`), şifreyi panelden değiştir.

## Güncelleme
`git pull` ve `docker compose up -d --build`. Veriler ve oturumlar korunur. Öncesinde yedek al.

## Yedek
`docker compose exec -T db sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysqldump -u root --single-transaction mes' > yedek.sql`

## Dikkat
- `.env` repoya girmez; güvenli bir yerde kopyası dursun. Silinip yeniden üretilirse uygulama eski veritabanına bağlanamaz.
- `docker compose down -v` **bütün verileri siler**. Durdurmak için `docker compose stop`.
- Seed şifreleri sadece hesap ilk oluşurken kullanılır; sonradan `.env`'i değiştirmek hesap şifresini değiştirmez.

## Herkese açmadan önce
- KPI hesabı düzeltilecek.
- Ziyaretçiye verilecek kısıtlı demo hesabı belirlenecek.
- Repo public olacaksa `CLAUDE.md` ve `docs` notları ayıklanacak.
