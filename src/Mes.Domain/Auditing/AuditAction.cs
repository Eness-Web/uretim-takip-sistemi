namespace Mes.Domain.Auditing;

/// <summary>
/// Denetim kaydındaki işlem türleri. Veritabanına sayı değil metin olarak yazılacak
/// (Infrastructure'da ayarlanacak), böylece araya yeni değer eklemek eski kayıtları bozmaz.
/// </summary>
public enum AuditAction
{
    Created,
    Updated,
    Deactivated,
    Reactivated,
    PasswordReset,
    RoleAssigned,
    RoleRemoved,
    PermissionsChanged,
    LoginSucceeded,
    LoginFailed,
    Cancelled,
    DowntimeStarted,
    DowntimeEnded,
    ReportSent,
    MachineStarted,
    ShiftClosed,
    Deleted,
    IpBlocked,
    IpUnblocked,
    AccountUnlocked,
    SessionEnded,
    AccessChanged,
    Edited
}
