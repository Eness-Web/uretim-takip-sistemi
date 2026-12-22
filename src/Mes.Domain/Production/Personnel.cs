namespace Mes.Domain.Production;

/// <summary>
/// Makinede çalışan kişi (operatör). Giriş hesabı DEĞİLDİR: makineye makine hesabıyla girilir,
/// işlemi yapan kişi bu listeden seçilir. Silinmez, pasife alınır; geçmiş kayıtlarda adı kalır.
/// </summary>
public class Personnel
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}
