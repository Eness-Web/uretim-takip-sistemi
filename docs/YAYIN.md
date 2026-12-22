# Yayına alma (Docker)

Paket üç parçadan oluşur: `web` (Caddy, HTTPS), `app` (uygulama), `db` (MySQL 8.4). Veritabanı dışarıya kapalıdır.

## Kurulum (Linux sunucu, Docker kurulu)
1. Repoyu sunucuya al.
2. `sh tools/create-env.sh demo.example.com` → rastgele şifrelerle `.env` oluşur (alan adı yoksa boş bırak: `localhost`).
3. Alan adının DNS kaydını sunucuya yönlendir; 80 ve 443 portlarını aç.
4. `docker compose up -d --build` → tablolar ve sahte veriler ilk açılışta kendiliğinden kurulur.
5. Kullanıcı adı `yonetici` ile gir (şifre `.env` → `SEED_ADMIN_PASSWORD`), şifreyi panelden değiştir.

## Kurulum (Windows 10/11 Pro, fabrika içi ağ)
1. Yönetici PowerShell: `wsl --install`, bilgisayarı yeniden başlat.
2. `winget install -e --id Git.Git` ve `winget install -e --id Docker.DockerDesktop`; Docker Desktop'ı aç, ayarlarından oturum açılınca başlamasını seç.
3. Repoyu `C:\Mes` klasörüne al ve o klasöre geç.
4. `& "C:\Program Files\Git\bin\sh.exe" tools/create-env.sh 192.168.1.50` (bu bilgisayarın sabit IP'si; sadece kendisi kullanacaksa IP yazma: site ağa kapalı kurulur, `https://localhost` ile girilir).
5. Boş başlamak için ilk açılıştan **önce** `.env` içinde `SEED_FILL_HISTORY=false` yap.
6. `docker compose up -d --build`, sonra `https://192.168.1.50`. Sertifika uyarısı normaldir (iç ağda herkese açık sertifika alınamaz).
7. Diğer cihazlar açamıyorsa Windows Güvenlik Duvarı'nda 80 ve 443'e izin ver.

## E-posta (SMTP)
Ayar yoksa raporlar kimseye gitmez, `/data/mail` klasörüne yazılır. Gerçek gönderim için `.env` dosyasına `EMAIL_MODE=Smtp`, `EMAIL_FROM`, `SMTP_HOST`, `SMTP_PORT=587`, `SMTP_USER`, `SMTP_PASSWORD` ekle (örnek: `.env.example`), sonra `docker compose up -d`.
- Resend: `SMTP_HOST=smtp.resend.com`, `SMTP_USER=resend`, `SMTP_PASSWORD` = API anahtarı (yetkisi "Sending access" yeter). `EMAIL_FROM`, Resend'de doğrulanmış alan adından olmalı; alan adı yoksa `onboarding@resend.dev` ile sadece Resend hesabının kendi adresine gönderilebilir. Ücretsiz planda günde 100, ayda 3.000 e-posta.
- Gmail: 2 adımlı doğrulama açık olmalı; şifre olarak hesabın şifresi değil **uygulama şifresi** yazılır (boşluksuz).
- 465 portu desteklenmez. Yönetim Merkezi → Rapor Alıcıları → "Deneme gönder" ile sına.
- Geliştirme bilgisayarında: `powershell -ExecutionPolicy Bypass -File tools/smtp-ayarla.ps1` (kapatmak için `-Kapat`).
- Raporlar elle gönderilir (Rapor Alıcıları → Haftalık / Aylık Gönder). Otomatik gönderim kapalıdır; istenirse `Reporting:SchedulerEnabled=true` (Pazartesi ve ayın 1'i 06:00).

## Güncelleme
`git pull` ve `docker compose up -d --build`. Veriler ve oturumlar korunur. Öncesinde yedek al.

## Yedek
`docker compose exec -T db sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysqldump -u root --single-transaction mes' > yedek.sql`

## Dikkat
- `.env` repoya girmez; güvenli bir yerde kopyası dursun. Silinip yeniden üretilirse uygulama eski veritabanına bağlanamaz.
- `docker compose down -v` **bütün verileri siler**. Durdurmak için `docker compose stop`.
- Seed şifreleri sadece hesap ilk oluşurken kullanılır; sonradan `.env`'i değiştirmek hesap şifresini değiştirmez.

## Herkese açmadan önce
- Ziyaretçiye verilecek kısıtlı demo hesabı belirlenecek.
- Repo public olacaksa `CLAUDE.md` ve `docs` notları ayıklanacak.
