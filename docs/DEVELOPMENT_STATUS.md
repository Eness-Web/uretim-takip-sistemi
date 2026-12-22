# Geliştirme Durumu

_Son güncelleme: 2026-12-22_

## Mevcut mimari
- .NET 8, katmanlı: Domain / Application / Infrastructure / Web, tests (xUnit).
- Frontend: Blazor Web App, **Interactive Server** (ayrı Web API yok). Tailwind v4 (`src/Mes.Web`: `npm install`, sonra `npm run css`).
- EF Core + MySQL (Pomelo), ASP.NET Core Identity, policy tabanlı izin (`PermissionKeys`), audit log.
- **Karar (2026-12-21, Enes):** Server yapısında kalınıyor; talimattaki güvenlik maddeleri bu yapıda uygulanıyor. WASM + Web API geçişi şimdilik yok.

## Tamamlanan modüller
- Identity + rol/izin modeli, kullanıcı yönetimi (pasife alma), audit log, demo seed (A/B/C hatları).
- Eski uygulamanın birebir görünümüyle: ana pano, hat detay penceresi, makine detay, tanklar, kapasiteler, raporlar (7/30 gün), Yönetim Merkezi, operatör ekranı (açık tema), giriş sayfası.
- **Güvenlik 1. modül – brute force ve IP güvenliği:**
  - Hesap kilidi 5 deneme / 10 dk (`IdentitySettings`).
  - `LoginAttempts`, `BlockedIpAddresses`, `SecurityEvents` tabloları (migration `SecurityLoginAttemptsIpBlocks`). Kilit bilgisi Identity'nin `LockoutEnd` alanında; ayrı `AccountLockouts` tablosu yerine kilitlenme/açılma `SecurityEvents`'e yazılıyor.
  - IP eşiği: 15 dk'da 20 başarısız giriş → 15 dk geçici engel (`appsettings` → `Security`). Başarılı girişler ve engelliyken gelen istekler sayılmaz; engel bitince/kaldırılınca sayım sıfırdan başlar.
  - IP sadece `Security:TrustedProxies` listesindeki proxy'lerden `X-Forwarded-For` ile alınır; liste boşsa bağlantı IP'si. IPv4-mapped adresler normalize edilir.
  - Tek hata mesajı (hatalı şifre / kullanıcı yok / pasif / kilitli aynı); IP engelinde ayrı ama hesapla ilgisiz mesaj.
  - Yönetici sayfası `/admin/security`: engelli IP'ler (kalıcı engelle / kaldır), kilitli hesaplar (kilidi aç), güvenlik olayları, giriş denemeleri. İzinler `security.view`, `security.manage`; tüm işlemler audit log'da.

- **Güvenlik 2. modül – oturum takibi:**
  - `UserSessions` tablosu (migration `UserSessions`, `UserSessionLastSeen`): her cihaz ayrı oturum; giriş zamanı, son aktivite, son görülme, IP, tarayıcı, bitiş nedeni. Oturum numarası cookie'de `mes:sid` claim'i.
  - Her HTTP isteğinde cookie + oturum kaydı kontrol edilir (`SessionCookieValidator`); açık Blazor bağlantısı dakikada bir (`SessionRevalidatingAuthenticationStateProvider`). Açık sayfa dakikada bir `/session/status` sorar (aktivite sayılmaz), oturum kapanmışsa giriş ekranına döner.
  - Aktivite = gerçek etkileşim (tıklama/tuş/kaydırma → `/session/activity`, sayfa geçişi). Otomatik yenilemeler sayılmaz.
  - 30 dk hareketsizlikte oturum kapanır. **Enes'in kararı (2026-12-21):** Operatör, Sistem Yöneticisi ve Fabrika Direktörü için süre sınırı yok → rol adıyla değil, `session.no-idle-timeout` yetkisiyle (seed bu üç role verir; panelden değiştirilebilir). Yetki girişte okunur.
  - 8 saat hiç istek gelmeyen oturum "terk edilmiş" sayılıp kapanır (tarayıcı kapanmış; süre sınırı olmayanlar dahil, açık ekranları etkilemez).
  - Çıkış → o oturum kapanır; pasife alma → tüm oturumları kapanır; yönetici Güvenlik sayfasından tek oturumu sonlandırabilir (audit + güvenlik olayı).
  - Seed'e "Fabrika Direktörü" rolü eklendi (üretim/rapor/tank görüntüleme).

- **Makine hesapları, erişim alanı ve operatör kuralları (2026-12-21, Enes'in isteği):**
  - Girişteki "Yönetici olarak gir / Operatör olarak gir" butonları ve demo giriş kodu kaldırıldı (`DemoOptions` yok). Sahte geçmiş artık `Seed:FillHistory` ayarıyla doldurulur.
  - Makineler anonim: her hatta "Makine 1…5" (A/B/C, toplam 15). Eski kurulumda adlar seed'de yeniden yazılır, eksik makine eklenir (Id'ler korunur).
  - Yetki modeli NAS mantığı: **rol = ne yapabilir**, **erişim alanı = nerede** (`UserAccessGrants` tablosu, migration `UserAccessGrants`). Bir satır: tüm fabrika / bir hattın tamamı / tek makine. Kullanıcı düzenleme ekranında "Erişim alanı" bölümünden atanır, audit'e yazılır.
  - 15 makine hesabı: `AMakine1` … `CMakine5`, hepsi "Operatör" rolünde, her biri sadece kendi makinesine erişir (şifre `Seed:OperatorPassword`, user-secrets). Tek makineli hesap operatör ekranında doğrudan makinesine gider.
  - Erişim alanı her yerde sunucuda uygulanır: pano, hat haftası, makine detayı, operatör ekranı, geçmiş, raporlar, makine listeleri. Alan dışındaki makine "bulunamadı" döner (adres çubuğuna Id yazmak işe yaramaz). Sadece makineye erişen kişi hat toplamlarını (hat üretimi/hedef) görmez.
  - Yeni rol "Hat Mühendisi" + örnek hesap `muhendis` (A Hattı); `production.edit-past` ile bitmiş vardiyaları da düzeltir, `production.delete` ile siler (Enes'in son kararı; migration `EngineerCanDelete`). Silme yetkisi rol ekranında "Geçmiş üretim kayıtlarını sil (iptal et)" olarak görünür, istenen role verilip alınır.
  - Seed artık var olan bir role sadece YENİ çıkan yetkileri ekler; rol ekranından kaldırılan yetki açılışta geri gelmez (son söz rol ekranında). Örnek `direktor` (tüm fabrika).
  - Operatör kuralları: vardiyada tek start, tek kapanış (üretim sonu); duruş çok kez açılabilir ama aynı anda tek açık duruş; **duruş arıza sebebi ve çözüm yazılmadan kapanmaz** (yeni `Cause` alanı, migration `RecordCauseAndCancelTime`).
  - Operatör kayıtları silemez, sadece **düzeltir** (start: ürün/not, duruş: neden/not/sebep/çözüm, kapanış: net/fire) ve sadece içinde bulunduğu vardiyada. Hat mühendisi geçmiş kayıtları da düzeltir ve siler (yetki rol ekranından yönetilir). Silme = iptal işareti + zaman, satır kalır. Eski/yeni değerler audit'e yazılır.
  - Eski tek "Demo Operatör" (`operator`) pasife alındı (silinmedi).
  - Erişim alanından önce açılmış ve hiç erişim satırı olmayan kullanıcılara bir kez "tüm fabrika" verildi (migration `BackfillPlantWideAccess`; ör. Enes'in yönetici hesabı panoda hiç hat görmüyordu).
  - Kullanıcı formunda (yeni ve düzenleme) "Görebileceği yer" bölümü: Tüm fabrika / A-B-C Hattı (hattın tamamı) / "Tek makine seç". Tek "Kaydet" kullanıcıyı ve erişim alanını birlikte yazar; hiçbir yer seçilmezse uyarı çıkar.
  - Sahte geçmiş süren vardiyaya artık yazılmıyor (önceden yazılan sahte "start" yüzünden operatör makineyi başlatamıyordu). Pano 30 sn'de bir kendini yeniler ("Canlı").
  - Çıkış düzeltmesi: aynı tarayıcıda başka sekmede başka kullanıcıyla girilince eski sekmedeki "Çıkış" anti-forgery hatası veriyordu. Çıkış uç noktası token istemiyor (çerez SameSite=Strict, risk yok), oturum zaten düşmüşse direkt giriş sayfasına gider.
  - Yönetici şifre değiştirme: Kullanıcılar → "Şifre değiştir" ve yeni kullanıcı formunda **"Güçlü şifre öner"** (16 karakter, kriptografik rastgele, karışan karakter yok, Göster/Gizle). Şifre kaydedildikten sonra bir daha gösterilmez; başka kullanıcının şifresi değişince o kullanıcının açık oturumları kapanır.

- **Raporlar: makine filtresi ve Excel (2026-12-22):**
  - Filtre artık makine adıyla: "Hepsi / Makine 1 … Makine 5" (her hattın aynı adlı makinesi birlikte). Tip adları (Dolum, Etiketleme…) hiçbir ekranda görünmüyor; `MachineType` sadece içeride birim/hesap için.
  - Excel indirme: `GET /reports/export` → `IReportExportService` (ClosedXML, MIT lisans). Raporlar: Genel Görünüm, Hat Verimliliği, Hat Duruşları, Gün Sonu. Aralık serbest, en fazla 366 gün.
  - Sayılar panoyla aynı motordan (`ProductionStats`). `reports.view` ve erişim alanı sunucuda uygulanır; hattın tamamını görmeyen kişiye hat toplamları yazılmaz. Makine filtresi makine satırlarını daraltır, hat toplamlarını değiştirmez.

- **Kullanıcı adı ve personel seçimi (2026-12-22, migration `UserNamesAndPersonnel`):** Giriş kullanıcı adıyla (e-posta isteğe bağlı bilgi, girişte geçmez; '@' yasak). Operatör ekranında start, duruş başlat/bitir ve kapanış için vardiya + operatör seçmek zorunlu; sunucu da denetler, seçilen vardiya o an çalışan vardiya olmalı. Kayda seçilen personelin adı yazılır, hesap `OperatorId`'de kalır. Personel listesi: Yönetim Merkezi → Personel (silinmez, pasife alınır). Kapanışta net yazılırken canlı yüzde (`MachineEfficiency.FromClosing`).
- **Hedef, plan ve rapor alıcıları (2026-12-22, migration `PlanQuantitiesAndRecipientUsers`):**
  - Geç kapanış: biten vardiyanın kapanışı 1 saat daha girilir ve düzeltilir (`ShiftSchedule.LateClosing`); o vardiyada start olmalı. Start ve duruş geçmiş vardiyaya yazılamaz.
  - Plan satırı haftalık (ayın 4 haftası; 4. hafta ay sonuna kadar) ya da günlüktür ve adet zorunludur. Hattın ay toplamı (haftalık + günlük) aylık hedefi aşamaz; hedef yoksa plan girilmez; hedef planın altına indirilemez.
  - Rapor alıcısı = kullanıcı + e-posta (kurumsal/kişisel). Herkese ayrı e-posta gider; içerik gönderim anındaki role (`reports.view`) ve erişim alanına göre süzülür. Kullanıcısı olmayan eski alıcıya, pasif ya da yetkisi alınmış kullanıcıya gitmez. Bir adres hata verirse diğerleri yine alır.
  - Raporlar elle gönderilir; otomatik gönderim kapalı (Enes'in kararı, 2026-12-22). Kod duruyor: `Reporting:SchedulerEnabled=true` → Pazartesi 06:00 geçen hafta, ayın 1'i 06:00 geçen ay. Sağlayıcı: Resend (SMTP ile).
  - E-posta düzeni: başlık kartı + hat başına kart (toplam duruş, toplam üretim, en sık nedenler, dönemin planı).
  - Tanklar: görme `tanks.view`, güncelleme `tanks.manage`; Roller ekranından yönetilir.
- **Yayın paketi (2026-12-22):** `docker-compose.yml` = Caddy (HTTPS) + uygulama + MySQL; kurulum `docs/YAYIN.md`. Yayında migration açılışta uygulanır (`Database:MigrateOnStartup`), çerez anahtarları kalıcı klasörde (`DataProtection:KeysPath`). Şifreleri `tools/create-env.sh` üretir. GitHub Actions (`ci.yml`) her gönderimde testleri çalıştırır ve paketi temiz Linux'ta kurup dener (`tools/docker-smoke-test.sh`). Bu bilgisayarda Docker kurulu değil.

- **Verim (KPI) ve canlı pano (2026-12-22, Enes'in tarifi):**
  - Her hatta sıra aynı: Makine 1 besleme, **Makine 2 dolum (ana makine, hat üretimi buradan)**, 3 paketleme, 4 barkod, 5 paletleme. 1-2 adet, 3-4 koli, 5 palet sayar.
  - Kapasite = makine × ürün, 8 saatlik vardiya; hat başına 3 ürün. Ürün operatörün start'ta seçtiği üründür; düğmede o makinenin kapasitesi yazar.
  - Vardiya verimi: kapanış varsa net / kapasite, yoksa 1 - duruş / geçen süre. Gün = vardiyaların süre ağırlıklı ortalaması. Hat = verisi olan makinelerin ortalaması.
  - Kapanış, o anki kapasiteyi kaydın içinde saklar (`ProductionRecord.CapacityPerShift`): kapasite sonradan değişse de geçmiş yüzdeler değişmez.
  - Vardiyayı aşan duruş her vardiyaya kendi payı kadar yazılır. Raporda makine filtresi hat verimini değiştirmez.
  - Canlı: operatör işlemi → `IProductionNotifier` → açık panolar anında yenilenir (tek sunucu içi). Ayrıca 30 sn'de bir yenileme sürer.
  - Seed, içinde herhangi bir kayıt olan vardiyaya artık sahte üretim eklemez.

## Devam eden
- Yok.

## Son değişiklikler
- Makine hesapları / erişim alanı / operatör kuralları (yukarıda). `IOperatorService.CancelClosingAsync` kaldırıldı; yerine `GetEditAsync`, `EditAsync`, `CancelAsync`. `EndDowntimeAsync` artık `DowntimeEndModel` alıyor.

## Bilinen eksikler / farklar
- Güvenlik (2026-12-22): MySqlConnector 2.6.2'ye çekildi (GHSA-473q-m89c-ghf8), CSP / X-Frame-Options / nosniff / Referrer-Policy başlıkları eklendi. Satır içi betik yasak: yeni betik `wwwroot/js` altına yazılır. İki adımlı giriş yok.
- Güvenlik denetimi düzeltmeleri (2026-12-22, Semgrep + sızma bulguları): (1) Seed artık yeniden başlatınca kaldırılmış erişimi geri getirmiyor ve adı değişen yöneticiyi yeniden yaratmıyor. (2) Yetki yükseltme engeli: kullanıcı kendinde olmayan yetkileri veren rol atayamaz, kendinden yetkili kullanıcıyı değiştiremez/şifresini sıfırlayamaz (`IPermissionService` yetki kümesi metotları + `UserService`). (3) Uzun kullanıcı adıyla girişte 500 hatası giderildi (denetim `EntityId` taşması). (4) Girişte zaman farkı sahte hash doğrulamasıyla kapatıldı. Testler: `DatabaseSeederTests`, `AccountServiceTests`, `UserServiceTests` (yükseltme). Tümü 165/165 geçiyor. Açık kalan (düşük): makine hesaplarının ortak demo şifresi (vitrin kolaylığı), eski giriş denemesi saklama politikası.
- E-postalar SMTP ayarı girilene kadar gerçekten gitmez, `src/Mes.Web/App_Data/mail` klasörüne `.eml` yazılır; ekran bunu söyler. Ayar: `tools/smtp-ayarla.ps1` (geliştirme) / `.env` (yayın, `docs/YAYIN.md`). Rapor Alıcıları'nda "Deneme gönder" var. Gerçek bir sunucuyla henüz denenmedi; testler sahte yerel SMTP sunucusuyla.
- Plan ve hedef ekranı sadece içinde bulunulan ayı gösterir.
- Yerel veritabanı boş başlıyor (Enes'in isteği, 2026-12-22): üretim, duruş, start, hedef ve plan kayıtları silindi; geliştirmede `Seed:FillHistory` kapalı. Yedek: `src/Mes.Web/App_Data/yedek/` (repoya girmez). Docker demosunda sahte geçmiş `SEED_FILL_HISTORY` ile açık kalır.
- Talimattan kalanlar: bölüm yönetimi, kullanıcıya özel izin, sistem izleme paneli, SignalR, offline.
- Refresh token rotation: Blazor Server'da token yok; karşılığı sunucu tarafı oturum kaydı. WASM + API'ye geçilirse yapılacak.
- Talimattan sapma (Enes'in onayıyla): süre sınırı olmayan roller 30 dk kuralının dışında; en yetkili hesap (Sistem Yöneticisi) da dahil.
- Eski giriş denemesi / güvenlik olayı / oturum kayıtları için saklama (temizleme) politikası henüz yok.

## Derleme / test
- `dotnet build Mes.sln`: 0 hata. `dotnet test`: 156/156 başarılı (2026-12-22). Yönetim Merkezi (hedef, plan, alıcı, gönderim) ve geç kapanış, bellekte çalışan geçici bir kopyada tarayıcıyla denendi. Tarayıcıda iki ayrı oturumla (direktör + AMakine5) start → duruş → bitiş → kapanış aynı saniyede panoya yansıdı; mühendis hesabıyla silme denendi. Şifre öneri ekranı tarayıcıda denenmedi.
- Tarayıcıda: giriş ekranında demo butonları yok; `AMakine1` panoda sadece A Hattı / Makine 1'i görüyor; `/production/machine/2` "Makine bulunamadı", `/operator?machine=2` erişilemiyor; `/operator` doğrudan Makine 1'e gidiyor; geçmişte "Düzelt" var, "Sil" yok.
- Vardiya dışı düzeltme yasağı testlerle doğrulandı (tarayıcıda denenmedi).

## Sıradaki adım
- **Karar (2026-12-22):** proje canlıda kullanılmayacak, portfolyo sitesinde vitrin olacak. Herkese açılacak temiz kopya ayrı klasörde: `Documents\Mes-Vitrin` (kişisel notlar ve eski geçmiş yok).
- GitHub: private repo `Eness-Web/uretim-takip-sistemi` (`main`). Sırlar repoda yok (user-secrets).
- Sonra: kayıt saklama/temizleme politikası, ya da talimattaki sıradaki madde.
