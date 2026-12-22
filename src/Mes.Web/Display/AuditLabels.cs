using Mes.Domain.Auditing;

namespace Mes.Web.Display;

/// <summary>Denetim kaydındaki enum/tip değerlerinin ekrandaki Türkçe karşılıkları.</summary>
public static class AuditLabels
{
    public static string Action(AuditAction action) => action switch
    {
        AuditAction.Created => "Oluşturuldu",
        AuditAction.Updated => "Güncellendi",
        AuditAction.Deactivated => "Pasife alındı",
        AuditAction.Reactivated => "Aktif edildi",
        AuditAction.PasswordReset => "Şifre sıfırlandı",
        AuditAction.RoleAssigned => "Rol atandı",
        AuditAction.RoleRemoved => "Rol kaldırıldı",
        AuditAction.PermissionsChanged => "Yetkiler değişti",
        AuditAction.LoginSucceeded => "Giriş yaptı",
        AuditAction.LoginFailed => "Giriş başarısız",
        AuditAction.IpBlocked => "IP engellendi",
        AuditAction.IpUnblocked => "IP engeli kaldırıldı",
        AuditAction.AccountUnlocked => "Hesap kilidi açıldı",
        AuditAction.SessionEnded => "Oturum sonlandırıldı",
        AuditAction.AccessChanged => "Erişim alanı değişti",
        AuditAction.Edited => "Düzeltildi",
        _ => action.ToString()
    };

    public static string EntityType(string type) => type switch
    {
        "User" => "Kullanıcı",
        "IpAddress" => "IP adresi",
        "UserSession" => "Oturum",
        "Role" => "Rol",
        _ => type
    };

    /// <summary>
    /// Details JSON'unu okunur satırlara çevirir: {"Added":["a","b"]} → "Added: a, b".
    /// JSON bozuksa ham metni döner (ekran asla patlamasın).
    /// </summary>
    public static IReadOnlyList<string> DetailLines(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                return [json];
            }

            return doc.RootElement.EnumerateObject()
                .Select(p => $"{Key(p.Name)}: {Format(p.Value)}")
                .ToList();
        }
        catch (System.Text.Json.JsonException)
        {
            return [json];
        }
    }

    // Servislerin yazdığı JSON alan adları İngilizce (kod içi); ekranda Türkçe görünsün.
    private static readonly Dictionary<string, string> KeyNames = new()
    {
        ["Added"] = "Eklenen",
        ["Removed"] = "Kaldırılan",
        ["AddedRoles"] = "Eklenen roller",
        ["RemovedRoles"] = "Kaldırılan roller",
        ["Roles"] = "Roller",
        ["Role"] = "Rol",
        ["Permissions"] = "Yetkiler",
        ["Before"] = "Önce",
        ["After"] = "Sonra",
        ["FullName"] = "Ad soyad",
        ["Email"] = "E-posta",
        ["UserName"] = "Kullanıcı adı",
        ["Name"] = "Ad",
        ["Description"] = "Açıklama",
        ["Reason"] = "Sebep",
    };

    private static readonly Dictionary<string, string> PermissionNames =
        Mes.Domain.Authorization.PermissionCatalog.All.ToDictionary(p => p.Key, p => p.Name);

    private static string Key(string name) => KeyNames.GetValueOrDefault(name, name);

    private static string Format(System.Text.Json.JsonElement value) => value.ValueKind switch
    {
        System.Text.Json.JsonValueKind.Array => value.GetArrayLength() == 0
            ? "—"
            : string.Join(", ", value.EnumerateArray().Select(Format)),
        System.Text.Json.JsonValueKind.Object => string.Join(", ",
            value.EnumerateObject().Select(p => $"{Key(p.Name)}={Format(p.Value)}")),
        // Yetki anahtarıysa (ör. "auditlog.view") okunur adını göster.
        System.Text.Json.JsonValueKind.String => PermissionNames.GetValueOrDefault(value.GetString() ?? string.Empty)
                                                 ?? value.GetString() ?? string.Empty,
        System.Text.Json.JsonValueKind.Null => "—",
        System.Text.Json.JsonValueKind.True => "evet",
        System.Text.Json.JsonValueKind.False => "hayır",
        _ => value.GetRawText()
    };

    /// <summary>Uyarı gerektiren işlemler ekranda farklı renkte görünsün.</summary>
    public static string BadgeClass(AuditAction action) => action switch
    {
        AuditAction.LoginFailed or AuditAction.Deactivated => "badge-warn",
        AuditAction.LoginSucceeded => "badge-muted",
        _ => "badge-ok"
    };
}
