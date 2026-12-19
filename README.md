# AAE Launcher v4.0

**Geliştirici:** Abdullah Asım Ersin (`© 2026`)  
**Lisans:** MIT (Horizon / gerdaroot açık kaynak atıfları `LICENSE` dosyasında korunmuştur)

## Özellikler
- **Modern WPF Arayüzü (`v4.0`):** Çerçevesiz koyu cam tasarım, özel altıgen AAE logosu, tema vurgu rengi (Mor-Cyan / Zümrüt / Yakut) ve dil tercihi (TR / EN).
- **Sınırsız Çevrimdışı Hesap & Çoklu Sürüm:** AAE Rust 26.3 (Vulkan/DX12) ve Mojang Java sürümleri (`1.8.9`–`1.21.4`).
- **Ağ & Performans Optimizasyonları:** Dahili `NetBoostTunnel` (`TCP_NODELAY`), `ChunkBatchReceived` 8.0f chunk akış kontrolü, `presentMode:immediate` (Hz kilitsiz FPS), hızlı dünya kaydı (`syncChunkWrites:false`).
- **Donanım Otomatik Profili:** GPU/RAM/CPU algılayıp **Düşük Sistem / Dengeli / Maksimum FPS** ön ayarlarını tek tıkla uygular.
- **Dünya Yedekleme & Kurtarma:** Kayıtlı dünyaları tek tıkla `.zip` yedekleme ve geri yükleme.
- **Mod & Kaynak Paketi Yöneticisi:** `.zip` kaynak paketleri ve `.jar` modları kolayca ekle/kaldır.
- **Çökme Raporlayıcı (Crash Helper):** Beklenmedik çıkışlarda `latest.log` özetini Türkçe analiz eder.
- **GitHub Otomatik Güncelleyici & Ortak Kozmetik Kataloğu:** `GitHub Releases` üzerinden sürüm kontrolü, `AAE-Web-Installer.exe` (~150 KB) ve `cosmetics/registry.json` üzerinden ortak AAE skin/pelerin senkronizasyonu.

## Otomatik Derleme (GitHub Actions)
Depoya yeni bir sürüm etiketi (`git tag v4.0.0 && git push origin v4.0.0`) gönderdiğinizde `.github/workflows/release.yml` otomatik olarak `AAE-Launcher.exe`, `AAE-Web-Installer.exe` ve `SHA256SUMS.txt` dosyalarını derleyip **GitHub Releases** altında yayınlar.
