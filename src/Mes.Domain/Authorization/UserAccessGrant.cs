namespace Mes.Domain.Authorization;

/// <summary>
/// Kullanıcının "nereye" erişebildiği (NAS'taki klasör izni gibi). Rol "ne yapabilir"i söyler, bu tablo "nerede"yi.
/// Bir satır şunlardan biridir:
/// - LineId ve MachineId boş → tüm fabrika
/// - LineId dolu → o hattın tamamı (hat toplamları dahil)
/// - MachineId dolu → sadece o makine (aynı hattaki diğer makineler ve hat toplamı görünmez)
/// Hiç satırı olmayan kullanıcı hiçbir üretim verisini göremez.
/// </summary>
public class UserAccessGrant
{
    public int Id { get; set; }

    public Guid UserId { get; set; }

    public int? LineId { get; set; }

    public int? MachineId { get; set; }

    public bool IsPlantWide => LineId is null && MachineId is null;
}
