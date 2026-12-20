# AAE Launcher v5.0 — Native Rust Edition

**Geliştirici:** Abdullah Asım Ersin (`© 2026`)  
**Lisans:** MIT (Horizon / gerdaroot açık kaynak atıfları `LICENSE` dosyasında korunmuştur)

## Yenilikler (`v5.0 — Rust Edition`)
- **Tamamen Native Rust Başlatıcı (`rust/`, `AAE-Launcher-Rust.exe`):** `.NET` bağımlılığı yok, `windows_subsystem = "windows"` ile sıfır CMD/PowerShell penceresi, ultra hızlı açılış ve düşük RAM tüketimi (`eframe` / `egui` + gömülü altıgen AAE logosu).
- **Zero-GC Native Rust NetBoost Tüneli (`rust/src/netboost.rs`):** Sunuculara `TCP_NODELAY` ile yerel yüksek hızlı tünel açar, canlı aktarım istatistiği ve anlık TCP ping ölçümü sunar.
- **Dahili Win32 PID Fare Kilidi (`rust/src/mouselock.rs`):** Sadece oyun penceresi odaktayken `ClipCursor` uygular, Alt+Tab veya oyun çıkışında anında serbest bırakır.
- **Donanım Algılama & Otomatik FPS Profili:** CPU/RAM algılayıp **Düşük Sistem / Dengeli / Maksimum FPS** ön ayarlarını tek tıkla uygular.
- **Dünya Yedekleme & Kurtarma (`.zip`):** Tek oyunculu dünyaları tek tıkla yedekler ve geri yükler.
- **Türkçe Çökme Raporlayıcı (Crash Helper):** Beklenmedik kapanmalarda `latest.log` özetini Türkçe analiz eder.
- **GitHub Otomatik Güncelleyici & Ortak Kozmetik Kataloğu:** `GitHub Releases` sürüm kontrolü, `AAE-Web-Installer.exe` (~145 KB) ve `cosmetics/registry.json` üzerinden ortak AAE pelerin/skin senkronizasyonu.

## İndirme
En güncel derlemeler (`AAE-Launcher-Rust.exe`, `AAE-Launcher.exe`, `AAE-Web-Installer.exe`, `SHA256SUMS.txt`) **GitHub Actions** tarafından otomatik derlenip [Releases](https://github.com/Abdullaherain0131/AAE-Launcher/releases) altında yayınlanır.
