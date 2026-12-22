namespace Mes.Domain.Authorization;

/// <summary>Bir yetkinin panelde görünecek açıklaması.</summary>
/// <remarks>
/// "record" tipi: sadece veri taşıyan, değiştirilemez (immutable) küçük bir sınıf.
/// Eşitlik karşılaştırması ve ToString derleyici tarafından otomatik yazılır.
/// </remarks>
public sealed record PermissionDefinition(string Key, string Name, string Group, string? Description = null);

/// <summary>
/// Her yetki anahtarının Türkçe adı ve grubu. Seed bu listeyi Permissions tablosuna yazar.
/// Yeni bir anahtar eklediğinde buraya da satır eklemezsen test kırmızıya düşer
/// (PermissionCatalogTests), yani unutman mümkün değil.
/// </summary>
public static class PermissionCatalog
{
    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(PermissionKeys.UsersView, "Kullanıcıları görüntüle", "Kullanıcılar"),
        new(PermissionKeys.UsersManage, "Kullanıcı ekle / düzenle / pasife al", "Kullanıcılar"),
        new(PermissionKeys.UsersResetPassword, "Kullanıcı şifresi sıfırla", "Kullanıcılar"),

        new(PermissionKeys.RolesView, "Rolleri görüntüle", "Roller ve Yetkiler"),
        new(PermissionKeys.RolesManage, "Rol oluştur ve yetki ata", "Roller ve Yetkiler"),

        new(PermissionKeys.AuditLogView, "Denetim kayıtlarını görüntüle", "Denetim"),

        new(PermissionKeys.SecurityView, "Güvenlik kayıtlarını görüntüle (IP, giriş denemeleri)", "Güvenlik"),
        new(PermissionKeys.SecurityManage, "IP engelle / kaldır, hesap kilidini aç, oturum sonlandır", "Güvenlik"),
        new(PermissionKeys.SessionNoIdleTimeout, "Oturum süre sınırı yok (hareketsizlikte kapanmaz)", "Güvenlik",
            "Sadece sürekli açık kalması gereken ekranları kullanan rollere verin; yetkisiz erişim riskini artırır."),

        new(PermissionKeys.ProductionView, "Üretim verilerini görüntüle", "Üretim"),
        new(PermissionKeys.ProductionRecord, "Üretim / duruş kaydı gir ve vardiyasında düzelt", "Üretim"),
        new(PermissionKeys.ProductionEditPast, "Geçmiş vardiya kayıtlarını düzelt", "Üretim",
            "Operatör sadece içinde bulunduğu vardiyayı düzeltir; bu yetkiyle bitmiş vardiyalar da düzeltilir."),
        new(PermissionKeys.ProductionDelete, "Geçmiş üretim kayıtlarını sil (iptal et)", "Üretim",
            "Başlatma, duruş ve üretim sonu kayıtlarını siler. Kayıt veritabanından silinmez, iptal edilmiş olarak işaretlenir; iz kalır."),
        new(PermissionKeys.ProductionManage, "Hedef, plan ve rapor alıcılarını yönet", "Üretim"),
        new(PermissionKeys.CapacitiesManage, "Makine kapasitelerini düzenle", "Üretim"),

        new(PermissionKeys.TanksView, "Tankları görüntüle", "Tanklar"),
        new(PermissionKeys.TanksManage, "Tank seviyesini güncelle", "Tanklar"),

        new(PermissionKeys.ReportsView, "Raporları görüntüle", "Raporlar"),
    ];
}
