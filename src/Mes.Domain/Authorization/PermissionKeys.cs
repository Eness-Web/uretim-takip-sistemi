using System.Reflection;

namespace Mes.Domain.Authorization;

/// <summary>
/// Sistemdeki tüm yetki anahtarlarının TEK kaynağı.
/// Kod hiçbir zaman rol adı sormaz; sadece "kullanıcıda bu anahtar var mı?" diye sorar.
/// Hangi rolün hangi anahtara sahip olduğu veritabanındadır (RolePermissions), kodda değil.
/// </summary>
public static class PermissionKeys
{
    // Kullanıcı yönetimi
    public const string UsersView = "users.view";
    public const string UsersManage = "users.manage";          // ekle, düzenle, pasife al
    public const string UsersResetPassword = "users.reset-password";

    // Rol ve yetki yönetimi
    public const string RolesView = "roles.view";
    public const string RolesManage = "roles.manage";          // rol oluştur, yetki ata

    // Denetim kaydı
    public const string AuditLogView = "auditlog.view";

    // Güvenlik (IP engelleri, kilitli hesaplar, giriş kayıtları)
    public const string SecurityView = "security.view";
    public const string SecurityManage = "security.manage";   // IP engelle/kaldır, hesap kilidini aç, oturum sonlandır

    // Oturum: bu yetkiye sahip kullanıcının oturumu hareketsizlikte (30 dk) kapanmaz.
    public const string SessionNoIdleTimeout = "session.no-idle-timeout";

    // Üretim
    public const string ProductionView = "production.view";      // panolar, makine detayı
    public const string ProductionRecord = "production.record"; // operatör ekranından kayıt girme ve kendi vardiyasında düzeltme
    public const string ProductionEditPast = "production.edit-past"; // bitmiş vardiyaların kayıtlarını düzeltme (hat mühendisi)
    public const string ProductionDelete = "production.delete"; // başlatma/duruş/üretim sonu kaydını iptal etme (silme) — seed'de yönetici + hat mühendisi; rol ekranından değişir
    public const string ProductionManage = "production.manage"; // hedefler, rapor alıcıları, rapor gönderimi

    public const string CapacitiesManage = "capacities.manage"; // makine kapasitelerini düzenleme

    // Tanklar
    public const string TanksView = "tanks.view";
    public const string TanksManage = "tanks.manage";          // seviye/basınç güncelleme

    // Raporlar
    public const string ReportsView = "reports.view";

    /// <summary>
    /// Yukarıdaki tüm sabitlerin listesi. Reflection ile bir kez toplanır;
    /// yeni bir sabit eklediğinde bu listeyi elle güncellemen gerekmez.
    /// Seed verisi bu listeden Permissions tablosunu doldurur.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = typeof(PermissionKeys)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .ToList();
}
