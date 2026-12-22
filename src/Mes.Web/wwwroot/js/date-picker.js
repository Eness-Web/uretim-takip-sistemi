// Görünmez tarih kutusuna (data-open-picker) tıklanınca takvimi açar.
// Satır içi onclick yerine ayrı dosyada: güvenlik kuralı (CSP) satır içi betiğe izin vermez.
document.addEventListener("click", event => {
    const input = event.target instanceof Element && event.target.closest("input[data-open-picker]");
    if (!input) return;
    try { input.showPicker(); } catch { /* eski tarayıcı: kutu normal çalışır */ }
});
