# Üretim Takip Sistemi (MES)

Fabrikadaki makinelerin üretimini, duruşlarını ve verimini takip eden web uygulaması. Operatör kaydını makinenin başında girer, yönetici aynı anda panoda görür.

> Bu bir portföy projesidir. Hat, makine, ürün ve kullanıcı adlarının hepsi uydurmadır, sayılar sahte veridir.

![Yönetici panosu](docs/ekranlar/pano.png)

## Neler yapıyor
- **Canlı pano:** 3 hat ve 15 makinenin verimi, duruşları ve tank dolulukları. Operatör kayıt girince açık panolar kendiliğinden yenilenir.
- **Operatör ekranı:** Makine başlatma, duruş kaydı, vardiya kapanışı. Duruş, arıza sebebi ve çözüm yazılmadan kapanmaz.
- **Hedef ve plan:** Aylık hedef, haftalık ya da günlük plan. Planın toplamı hedefi aşamaz.
- **Raporlar:** Haftalık ve aylık görünüm, Excel'e aktarma, e-postayla gönderme.
- **Roller ve yetkiler:** Roller panelden düzenlenir. Rol kişinin *ne* yapabileceğini, erişim alanı *nerede* yapabileceğini belirler (tüm fabrika, bir hat ya da tek makine).
- **Güvenlik ekranı:** Açık oturumlar, kilitli hesaplar, engelli IP'ler ve değişiklik geçmişi.

| Operatör ekranı | Raporlar |
|---|---|
| ![Operatör ekranı](docs/ekranlar/operator.png) | ![Raporlar](docs/ekranlar/raporlar.png) |
| **Hat detayı** | **Yönetim merkezi** |
| ![Hat detayı](docs/ekranlar/hat-haftasi.png) | ![Yönetim merkezi](docs/ekranlar/yonetim-merkezi.png) |
| **Güvenlik** | **Tanklar** |
| ![Güvenlik](docs/ekranlar/guvenlik.png) | ![Tanklar](docs/ekranlar/tanklar.png) |

## Teknolojiler
.NET 8, C#, Blazor (Interactive Server), Entity Framework Core, MySQL, ASP.NET Core Identity, Tailwind CSS, ClosedXML, xUnit, Docker, Caddy, GitHub Actions

## Yapı
Bağımlılık yönü içeriye doğrudur; iş kuralları veritabanını ve ekranı bilmez.

| Klasör | Görevi |
|---|---|
| `src/Mes.Domain` | Varlıklar ve temel kurallar |
| `src/Mes.Application` | Arayüzler, veri modelleri, hesaplar |
| `src/Mes.Infrastructure` | Veritabanı, kimlik, e-posta, Excel, sahte veri |
| `src/Mes.Web` | Blazor ekranları |
| `tests/Mes.Tests` | 156 otomatik test |

## Güvenlik
- Şifreler ASP.NET Core Identity ile hash'lenir; 5 hatalı denemede hesap 10 dakika kilitlenir, çok deneyen IP geçici engellenir.
- Yetki ve erişim alanı her işlemde sunucuda denetlenir. Kod rol adı sormaz, yetki sorar.
- Oturumlar sunucuda da tutulur ve uzaktan kapatılabilir. Çerezler `HttpOnly`, `Secure`, `SameSite=Strict`.
- Content-Security-Policy açıktır; satır içi betik çalışmaz, sayfa başka siteye gömülemez.
- Şifre ve anahtarlar repoda yoktur.

## Çalıştırma
Docker yeterli:

```sh
sh tools/create-env.sh
docker compose up -d --build
```

Adres `https://localhost`. Sertifika bu bilgisayarda üretildiği için tarayıcı uyarı verir. Kullanıcı adı `yonetici`, şifresi `.env` dosyasındaki `SEED_ADMIN_PASSWORD`. Tablolar ve sahte veriler ilk açılışta kurulur. Ayrıntılar: [docs/YAYIN.md](docs/YAYIN.md)

Testler: `dotnet test Mes.sln`

## Bilinen sınırlar
- Blazor Server sürekli bağlantı ister, çevrimdışı çalışmaz. Canlı yenileme tek sunucu içindir.
- İki adımlı giriş, otomatik yedek ve bağımsız bir güvenlik testi yoktur.
