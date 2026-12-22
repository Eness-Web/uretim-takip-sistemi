namespace Mes.Application.Production;

/// <summary>
/// "Üretim verisi değişti" haberi. Operatör makineyi başlatınca, durdurunca ya da kapatınca açık panolar beklemeden yenilenir.
/// Haber veri taşımaz: pano veriyi kendi yetki ve erişim alanıyla yeniden okur.
/// Tek sunucu içindir; birden çok sunucuya çıkılırsa ortak bir mesaj kanalı gerekir.
/// </summary>
public interface IProductionNotifier
{
    event Action? Changed;

    void Notify();
}
