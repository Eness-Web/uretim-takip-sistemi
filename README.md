# Üretim Takip Sistemi (MES)

Fabrikadaki makinelerin üretimini, duruşlarını ve verimini takip eden web uygulaması. Operatör kaydını makinenin başında girer, yönetici aynı anda panoda görür.

> Bu bir portföy projesidir. Hat, makine, ürün ve kullanıcı adlarının hepsi uydurmadır, sayılar sahte veridir.

## Canlı demo
🔗 **https://mes-demo-ve7b.onrender.com**

Demo giriş — her ekranı görür, kalıcı değişiklik yapmaz:

| Kullanıcı adı | Şifre |
|---|---|
| `ornek` | `Ornek12345` |

> Ücretsiz sunucuda barındırıldığından ilk açılış ~1 dakika sürebilir (sunucu uykudan uyanır). Tüm veriler sahtedir ve her açılışta sıfırlanır.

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
.NET 8, C#, Blazor (Interactive Server), Entity Framework Core, MySQL (canlı demo SQLite), ASP.NET Core Identity, Tailwind CSS, ClosedXML, xUnit, Docker

## Güvenlik öne çıkanları
- Şifreler hash'lenir; hatalı denemede hesap kilidi ve IP engeli devrededir.
- Yetki ve erişim alanı her işlemde sunucuda denetlenir: kod rol adına değil yetkiye bakar.
- Oturumlar sunucuda tutulur ve uzaktan kapatılabilir; güvenli çerezler ve Content-Security-Policy kullanılır.
