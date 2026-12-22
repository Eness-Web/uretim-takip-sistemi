// Oturum yardımcısı (sadece giriş yapmış kullanıcının sayfasında yüklenir).
// 1) Kullanıcı sayfada gerçekten bir şey yaptığında (tıklama, tuş, kaydırma, dokunma) sunucuya
//    en fazla dakikada bir "aktifim" sinyali gönderir; sunucu son aktivite zamanını günceller.
//    Otomatik yenilemeler sinyal göndermez: ekranı açık bırakıp gitmek oturumu canlı tutmaz.
// 2) Dakikada bir oturumun hâlâ geçerli olup olmadığını sorar (bu soru aktivite SAYILMAZ).
//    Oturum kapanmışsa (çıkış, yönetici sonlandırması, pasife alma, zaman aşımı) sayfa yenilenir
//    ve sunucu kullanıcıyı giriş ekranına yönlendirir.
(() => {
    const intervalMs = 60 * 1000;
    let lastPing = 0;

    const reloadIfSignedOut = (response) => {
        // Oturum geçersizse sunucu giriş sayfasına yönlendirir (redirect: 'manual' -> opaqueredirect).
        if (response.type === 'opaqueredirect' || response.status === 401) {
            window.location.reload();
        }
    };

    const ping = () => {
        const now = Date.now();
        if (now - lastPing < intervalMs) return;
        lastPing = now;
        fetch('session/activity', { method: 'POST', credentials: 'same-origin', redirect: 'manual' })
            .then(reloadIfSignedOut).catch(() => { });
    };

    for (const type of ['pointerdown', 'keydown', 'wheel', 'touchstart']) {
        window.addEventListener(type, ping, { passive: true, capture: true });
    }

    setInterval(() => {
        fetch('session/status', { credentials: 'same-origin', redirect: 'manual', cache: 'no-store' })
            .then(reloadIfSignedOut).catch(() => { });
    }, intervalMs);
})();
