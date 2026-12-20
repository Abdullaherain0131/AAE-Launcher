# AAE Launcher v5.1 — AAE Launcher Edition

**Geliştirici:** Abdullah Asım Ersin (`© 2026`)  
**Lisans:** MIT (Horizon / gerdaroot açık kaynak atıfları `LICENSE` dosyasında korunmuştur)

## Yenilikler (`v5.1.0`)
- **Modern Koyu Mor/Camgöbeği Glass WPF Arayüzü (`AAE-Launcher.exe`):** Sürüklenebilir özel çerçevesiz pencere, yuvarlatılmış cam kartlar, altıgen AAE logosu, sıfır CMD/PowerShell penceresi ve akıcı sekme geçişleri.
- **Dahili Otomatik Güncelleyici (Self-Updater):** Başlangıçta arka planda GitHub Releases üzerinden yeni sürümü otomatik denetler, Ana Sayfa'da bildirim bandı gösterir, `SHA256SUMS.txt` doğrulamasıyla güvenli ve tek tıkla sıfır-CMD atomik güncelleme yapar (ayrı web kurucuya gerek yoktur).
- **Temiz `AAE Launcher Edition` Oyun Açılışı & Pencere Başlığı:** Oyun açılış ekranında (GDI & wgpu/Vulkan) ve Win32 pencere başlığında tamamen temiz AAE markalaması.
- **Dahili AAE NetBoost Tüneli & Canlı Ping:** `TCP_NODELAY` + 128KB tampon + IPv4 öncelikli DNS ile düşük gecikmeli bağlantı ve `ChunkBatchReceived` (`8.0f`) ağ optimizasyonu.
- **Donanım Profilleyici, Dünya Yedekleme, Türkçe Çökme Analizi & Gardırop:** Tek tıkla FPS profilleri, `.zip` dünya yedekleme/geri yükleme, `latest.log` Türkçe çökme yardımcısı ve Skin/Pelerin stüdyosu.

## İndirme
En güncel sürüm (`AAE-Launcher.exe`, `SHA256SUMS.txt`, `manifest.json`) **GitHub Actions** tarafından otomatik derlenip [Releases](https://github.com/Abdullaherain0131/AAE-Launcher/releases) altında yayınlanır.
