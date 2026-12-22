# MES PROJESİ – ANA GELİŞTİRME VE MİMARİ TALİMATLARI

> Enes'in 2026-12-21 tarihli talimatı. Tüm geliştirme bu kurallara göre yürür.

## 1. Projenin Amacı

Bu proje, mevcut MES prototipinin bağımsız, sürdürülebilir, güvenli ve farklı işletmelerde kullanılabilecek bir yazılım hâline getirilmesini amaçlar.

Mevcut prototipteki iş kuralları, üretim süreçleri ve kullanıcı deneyimi korunacaktır.

Proje herhangi bir şirkete özel geliştirilmeyecektir. Şirket isimleri, kullanıcı bilgileri, üretim verileri, makine isimleri ve kurumu tanımlayabilecek diğer bütün bilgiler anonimleştirilecektir.

**Temel geliştirme prensipleri**
- Mevcut çalışan özellikleri gereksiz yere değiştirme.
- Mevcut arayüz tasarımını koru.
- Çalışan iş kurallarını koru.
- Güvenlikten ve veri bütünlüğünden ödün verme.
- Gereksiz karmaşıklıktan kaçın.
- Modüler, okunabilir ve sürdürülebilir kod yaz.
- SOLID prensiplerine uygun geliştirme yap.
- Her geliştirmede önce analiz et, ardından kontrollü değişiklik yap.

## 2. Teknoloji Mimarisi

| Katman | Teknoloji |
|---|---|
| Frontend | Blazor WebAssembly |
| Backend | ASP.NET Core Web API |
| Programlama dili | C# |
| ORM | Entity Framework Core |
| Veritabanı | MySQL 8.x |
| Gerçek zamanlı iletişim | SignalR |
| Kimlik doğrulama | ASP.NET Core Identity |
| Yetkilendirme | RBAC + Permission |
| Offline veri | IndexedDB |
| Mimari | Modüler Monolit |

**Mimari kurallar**
- Frontend doğrudan MySQL'e bağlanmayacaktır.
- Bütün veritabanı işlemleri backend API üzerinden yürütülecektir.
- İş kuralları frontend içerisinde tutulmayacaktır.
- Veritabanı erişimi EF Core üzerinden gerçekleştirilecektir.
- SignalR gerçek zamanlı bildirimler için kullanılacaktır.
- İlk aşamada mikroservis mimarisi kullanılmayacaktır.
- Modüller birbirinden bağımsız geliştirilebilir ve yönetilebilir olacaktır.

## 3. Mevcut Arayüzü Koruma

Mevcut arayüz yeniden tasarlanmayacaktır. Arayüz bilinçli olarak sade, anlaşılır ve operatör kullanımına uygun hazırlanmıştır.

Korunacaklar: renk paleti, sayfa yerleşimleri, buton tasarımları, menü yapısı, operatör ekranları, tablet uyumluluğu, kullanıcı etkileşimleri, mevcut kullanıcı deneyimi.

Yalnızca teknik zorunluluk nedeniyle değiştirilmesi gereken bağlantılar ve bileşenler düzenlenebilir. Mevcut tasarımı iyileştirme, yeniden tasarlama veya kişisel tercihe göre değiştirme girişiminde bulunma.

## 4. SOLID Prensipleri

Bütün backend geliştirmeleri SOLID prensiplerine uygun olmalıdır.

- **S – Single Responsibility:** Her sınıfın tek bir sorumluluğu olmalı (UserService yalnızca kullanıcı işlemleri, AuthenticationService kimlik doğrulama, ProductionService üretim süreçleri, NotificationService bildirimler). Tek sınıfta bütün işlemleri toplama.
- **O – Open/Closed:** Genişletmeye açık, mevcut davranışı değiştirmeye kapalı. Yeni özellik için çalışan kodu sürekli değiştirmek yerine uygun soyutlama kullan.
- **L – Liskov Substitution:** Alt sınıflar üst sınıfın yerine kullanılabilmeli, davranışı bozmamalı. Kalıtımı yalnızca gerçekten anlamlıysa kullan.
- **I – Interface Segregation:** Büyük interface'ler yerine amaca yönelik küçük interface'ler.
- **D – Dependency Inversion:** Dependency Injection kullan, interface üzerinden bağımlılık kur; veritabanı, bildirim ve dış servis bağımlılıklarını soyutla; iş mantığını altyapıdan ayır.

**SOLID uygulama kuralları:** Gereksiz interface oluşturma; her sınıf için otomatik interface üretme; gereksiz kalıtım ve soyutlama kullanma; sırf mimari güzel görünsün diye karmaşıklık oluşturma. Okunabilirlik ve sürdürülebilirliği önceliklendir; SOLID'i gerçek ihtiyaca göre uygula.

## 5. Kullanıcı, Rol ve Yetkilendirme Sistemi

Supabase Auth ve Supabase üzerindeki kullanıcı yönetimi tamamen kaldırılacak; kullanıcı ve yetkilendirme backend tarafında yönetilecektir.

**Temel tablolar:** Users, Roles, Permissions, UserRoles, RolePermissions, UserPermissions, Departments, UserDepartments.

**Örnek izinler:** production.view, production.create, production.edit, production.delete, machine.view, machine.manage, downtime.view, downtime.create, downtime.edit, reports.view, users.view, users.manage, roles.manage, permissions.manage, system.monitor, system.settings.

**Yetkilendirme kuralları**
- Kullanıcıya birden fazla rol atanabilmeli.
- Kullanıcıya özel izin atanabilmeli.
- Rol üzerinden gelen izinler desteklenmeli; kullanıcıya özel izinler ayrıca yönetilebilmeli.
- Bölüm bazlı erişim kontrolü bulunmalı.
- Ekran ve işlem bazlı yetkilendirme yapılabilmeli.
- Yetkilendirme mutlaka backend tarafında doğrulanmalı. Sadece frontend'de menü gizlemek güvenlik sağlamaz.

## 6. Bölüm Yönetimi

Sistem yöneticisi bölüm oluşturabilmeli, düzenleyebilmeli ve pasifleştirebilmelidir.

Başlangıç örnek bölümleri: Üretim, Dolum, Paketleme, Kalite, Bakım, Depo, Sevkiyat, Üretim Planlama, Bilgi İşlem, Yönetim. Bu bölümler sabit kodlanmamalı; yönetici yeni bölüm ekleyebilmeli.

**Bölüm yetkilendirme kuralları**
- Kullanıcı bir veya birden fazla bölüme atanabilmeli.
- Bölümün hangi modüllere erişebileceği belirlenebilmeli.
- Bölüm üyelerinin hangi ekranları görebileceği belirlenebilmeli.
- Her bölüm otomatik olarak bütün yetkilere sahip olmamalı; en az ayrıcalık prensibi.
- Bölüm ve yetki değişiklikleri audit log'a yazılmalı.

## 7. Kimlik Doğrulama ve Oturum Yönetimi

ASP.NET Core Identity veya onunla uyumlu güvenli bir yapı kullanılacaktır.

**Oturum politikası**
- Access token hedef süresi: 15 dakika.
- Hareketsizlik süresi hedefi: 30 dakika.
- Kullanıcı aktifse kontrollü oturum yenileme; her istekte gereksiz token yenileme yok.
- Refresh token rotation uygulanmalı.
- Çıkışta ilgili oturum geçersiz kılınmalı.
- Yönetici kullanıcıyı devre dışı bıraktığında aktif oturumları iptal edebilmeli.
- Farklı cihazlardaki oturumlar ayrı ayrı takip edilmeli.

**Güvenlik**
- Token ve oturum bilgileri güvenli saklanmalı.
- HttpOnly ve Secure cookie tabanlı saklama ile CSRF koruması değerlendirilmeli.
- SignalR bağlantılarında da kimlik ve yetki kontrolü yapılmalı.
- Süresi dolmuş veya iptal edilmiş oturumlar kullanılamamalı.
- Hareketsizlik kontrolü backend tarafından yapılmalı.
- Oturum ve refresh token sürelerini karıştırma; gerçek hareketsizlik sunucudaki son aktivite bilgisiyle yönetilmeli.

## 8. Brute Force ve IP Güvenliği

**Hesap kilitleme**
- 5 başarısız giriş sonrası hesap 10 dakika kilitlenmeli.
- Başarısız girişler kayıt altına alınmalı; tekrarlanan davranışlar izlenmeli.

**IP koruması**
- IP bazlı başarısız giriş takibi yapılmalı.
- Tekrarlanan saldırılarda geçici IP engellemesi uygulanabilmeli.
- Kalıcı IP engeli sistem yöneticisinin kontrolünde olmalı; yönetici engeli görüntüleyip kaldırabilmeli.

**Önemli notlar**
- Aynı IP'yi birden fazla kullanıcı kullanabilir; fabrikalardaki ortak NAT/ağ geçitleri dikkate alınmalı.
- Tek IP'den birkaç başarısız giriş yüzünden bütün ağı engelleme.
- IP adresi yalnızca güvenilir proxy yapılandırması üzerinden alınmalı.
- Hesap varlığını açığa çıkaran farklı hata mesajları kullanılmamalı.
- Yönetici için güvenli bir kurtarma mekanizması bulunmalı.

**Önerilen tablolar:** BlockedIpAddresses, LoginAttempts, AccountLockouts, SecurityEvents.

## 9. Sistem Yöneticisi Paneli

- **Kullanıcı yönetimi:** oluşturma, düzenleme, aktif/pasif, rol/izin/bölüm atama, aktif oturumları görüntüleme ve sonlandırma.
- **Sistem izleme:** API durumu, MySQL bağlantısı, SignalR bağlantısı, son yedekleme, toplam / aktif / pasif kullanıcı, aktif oturum sayısı, son giriş ve başarısız giriş kayıtları.
- **Oturum izleme:** kullanıcı adı, bölüm, giriş zamanı, son aktivite, IP, oturum durumu, oturumu sonlandırma.
- **Güvenlik yönetimi:** engellenmiş IP'ler, kilitlenmiş hesaplar, güvenlik olayları, başarısız girişler, yönetici işlem kayıtları.

Panel yalnızca gerekli sistem yönetimi izinlerine sahip kullanıcılara görünür. Normal kullanıcılar başkalarının oturumlarını, IP adreslerini veya güvenlik kayıtlarını göremez.

## 10. Gerçek Zamanlı İletişim – SignalR

Örnek: üretim kaydı oluşunca / miktar değişince ilgili ekranlar güncellenir; makine duruşu oluşunca ilgili panellere bildirim gider; yönetim panelleri güncel tutulur.

**Kurallar**
- MySQL gerçek zamanlı bildirim sistemi olarak kullanılmaz; SignalR backend üzerinden yönetilir.
- Kullanıcılar yalnızca yetkili oldukları verilerin bildirimlerini alır.
- Kullanıcı ve SignalR grupları sunucu tarafında doğrulanır; istemci kendi yetkisini belirleyemez.
- Bağlantı koptuğunda otomatik yeniden bağlanma; kaçırılan veriler API üzerinden tekrar alınır.

## 11. Offline Çalışma ve Veri Senkronizasyonu

Mevcut prototipteki offline çalışma mantığı korunur; Blazor WebAssembly tarafında IndexedDB kullanılır.

- Bağlantı kesilince uygun işlemler yerel kuyruğa alınır; bağlantı gelince sunucuya gönderilir.
- Yaklaşık 30 günlük offline kuyruk kapasitesi hedeflenir.
- Her kayıt benzersiz UUID ile izlenir; aynı kayıt birden fazla işlenmez (idempotency).
- Başarısız senkronizasyonlar tekrar denenebilir; hatalar kayıt altına alınır.
- Çakışan kayıtlar için açık bir çözüm politikası belirlenir.
- Offline kayıtların güvenliği ve veri bütünlüğü önceliklidir.

## 12. Veritabanı ve Veri Bütünlüğü

Hedef: MySQL 8.x.
- Foreign Key, gerekli yerlerde Unique Constraint, performans için uygun Index.
- Birden fazla tabloyu etkileyen işlemlerde Transaction.
- Hassas bilgiler düz metin saklanmaz; şifreler güvenli parola hash'iyle saklanır.
- Audit log normal kullanıcılar tarafından değiştirilemez.
- Silme işlemleri veri bütünlüğünü bozmayacak şekilde tasarlanır.
- Migration'lar kontrollü yürütülür.
- Supabase/PostgreSQL fonksiyonları, veri tipleri, sorguları ve özel davranışları doğrudan kopyalanmaz; MySQL'e uygun yeniden düzenlenir.
- Veri taşınmasa bile mevcut iş kuralları ve hesaplama sonuçları korunur.

## 13. Audit Log ve İşlem Geçmişi

Kayıt altına alınacaklar: kullanıcı oluşturma/güncelleme, rol / izin / bölüm değişikliği, oturum sonlandırma, IP engelleme, sistem ayarı değişikliği, üretim kaydı değişikliği.

Her kayıtta mümkünse: işlemi yapan kullanıcı, işlem türü, zaman, ilgili kayıt, önceki/sonraki değerler (gerektiğinde), işlem kaynağı. Audit log yetkisiz şekilde değiştirilemez veya silinemez.

## 14. Geliştirme Sırası

1. Mevcut proje ve veritabanı yapısının analizi.
2. Mevcut iş kurallarının belgelenmesi.
3. MySQL veritabanı şemasının oluşturulması.
4. ASP.NET Core Web API altyapısının kurulması.
5. Entity Framework Core yapılandırması.
6. ASP.NET Core Identity entegrasyonu.
7. Kullanıcı, rol ve izin sistemi.
8. Bölüm yönetimi.
9. Oturum ve token sistemi.
10. Brute force ve IP güvenliği.
11. Sistem yöneticisi paneli.
12. SignalR entegrasyonu.
13. Offline çalışma ve senkronizasyon.
14. Mevcut frontend'in API bağlantılarının değiştirilmesi.
15. Modül bazlı ve bütünleşik testler.
16. Anonimleştirme ve yayın öncesi güvenlik kontrolleri.

Her aşama tamamlanmadan sonrakine geçilmez.

## 15. Test ve Kalite Kontrolü

Her modülden sonra: birim, API, yetkilendirme, veritabanı işlemleri, offline senkronizasyon, SignalR bağlantı, hatalı giriş / hesap kilitleme ve veri bütünlüğü testleri. Mevcut iş kurallarının değişmediğini doğrulayan regresyon testleri hazırlanır. Derleme hataları ve kritik test hataları çözülmeden geliştirme tamamlanmış sayılmaz.

## 16. Claude Code Çalışma ve Token Verimliliği

- Yalnızca ilgili dosyaları incele; projeyi baştan tarama; analiz edilmiş mimariyi tekrar açıklama.
- Uzun plan ve rapor üretme; küçük bağımsız görevlerle ilerle; sonucu kısa bildir.
- Kullanıcı istemedikçe kapsam dışı geliştirme, gereksiz refactoring yapma; çalışan kodu sırf güzel görünsün diye değiştirme.
- Proje hafızası: kökte `CLAUDE.md`, durum için `docs/DEVELOPMENT_STATUS.md` (tamamlanan modüller, devam eden çalışmalar, son değişiklikler, bilinen hatalar, test/derleme durumu, sıradaki adım, önemli mimari kararlar). Her görev sonunda güncelle.
- `bin`, `obj`, `node_modules`, `.git` klasörlerini gereksiz inceleme (gerekirse erişilebilir).
- Değişiklikten önce: ilgili kodu incele, etkilenen alanları belirle, gereksiz dosyalara dokunma, mevcut mimariye uygun çözüm üret. Sonra derle ve test et.
- Token tasarrufu için güvenlik, test veya veri bütünlüğünden ödün verme.

## 17. Genel Geliştirme Talimatı

Her yeni özellikte sor: Gerçekten gerekli mi? Mevcut işleyişi bozuyor mu? SOLID'e uygun mu? Güvenlik açığı oluşturuyor mu? Arayüzü gereksiz etkiliyor mu? Bakımı kolay mı? Gereksiz karmaşıklık oluşturuyor mu?

**Önemli:** Kullanıcı açıkça istemedikçe mevcut arayüzü yeniden tasarlama, çalışan modülleri yeniden yazma veya kapsam dışı özellik geliştirme. Önce analiz et, kısa bir uygulama planı sun ve onaylanan kapsamda ilerle. Amaç prototipi bozmak değil, profesyonel bir mimariyle bağımsızlaştırmaktır.
