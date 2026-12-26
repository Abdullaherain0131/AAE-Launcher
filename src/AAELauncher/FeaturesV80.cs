using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

public partial class AAELauncherWindow : Window {
    // v8.0+ Studio & Utilities State
    private string customBgPath = "";
    private bool enableDiscordRpc = true;

    // Studio & Utilities Controls
    private Image shellBgImage;
    private Border shellBgScrim;
    private ToggleButton cbDiscordRpc;
    private TextBlock lblDiskCleanStatus, lblBgStatus, lblPackStatus, lblToolsPlaytime;

    private static BitmapSource LoadBitmapSourceSafe(string path) {
        try {
            if (!File.Exists(path)) return null;
            byte[] data = File.ReadAllBytes(path);
            BitmapImage bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(data);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        } catch { return null; }
    }

    // =========================================================================
    // 1. ONE-CLICK CURATED MODPACKS ("AAE Hazır Paketler")
    // =========================================================================
    private Border BuildCuratedModpacksCard() {
        Border card = MakeToolsCard("HAZIR MOD PAKETLERİ (TEK TIKLA KURULUM)");
        card.Margin = new Thickness(0, 0, 0, 12);
        StackPanel sp = (StackPanel)card.Child;

        sp.Children.Add(new TextBlock {
            Text = "Aşağıdaki sürüm kutusundan Java sürümünü seç ve tek tıkla hazır paketi kur:",
            FontSize = 11.8, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap
        });

        WrapPanel btns = new WrapPanel();
        Button bFps = MakeIconActionButton("Düşük PC Ultra FPS Paketi", BrushFrom("#0F766E"), Brushes.White, double.NaN, 34);
        bFps.Margin = new Thickness(0, 0, 8, 6);
        bFps.Click += (s, e) => InstallCuratedModpackAsync("Düşük PC Ultra FPS", new[] { "sodium", "lithium", "ferrite-core", "immediatelyfast", "entityculling" });

        Button bPvp = MakeIconActionButton("PvP Paketi", BrushFrom("#6D28D9"), Brushes.White, double.NaN, 34);
        bPvp.Margin = new Thickness(0, 0, 8, 6);
        bPvp.Click += (s, e) => InstallCuratedModpackAsync("PvP", new[] { "sodium", "lithium", "zoomify", "appleskin", "modmenu" });

        Button bSurv = MakeIconActionButton("Survival & Shader Paketi", BrushFrom("#1D4ED8"), Brushes.White, double.NaN, 34);
        bSurv.Margin = new Thickness(0, 0, 0, 6);
        bSurv.Click += (s, e) => InstallCuratedModpackAsync("Survival & Shader", new[] { "sodium", "iris", "lithium", "xaeros-minimap", "e4mc" });

        btns.Children.Add(bFps);
        btns.Children.Add(bPvp);
        btns.Children.Add(bSurv);
        sp.Children.Add(btns);

        lblPackStatus = new TextBlock {
            Text = "Paketler seçili sürümün kendi mod klasörüne kurulur.",
            FontSize = 11.2, Foreground = TextMuted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap
        };
        sp.Children.Add(lblPackStatus);
        return card;
    }

    private void InstallCuratedModpackAsync(string packName, string[] slugs) {
        string ver = (cmbStoreVersion != null && cmbStoreVersion.SelectedItem != null) ? cmbStoreVersion.SelectedItem.ToString() : "1.21.4";
        if (ver.StartsWith("AAE-Rust")) ver = "1.21.4";
        if (lblPackStatus != null) {
            lblPackStatus.Foreground = AccentCyan;
            lblPackStatus.Text = packName + " paketi (" + ver + ") indiriliyor...";
        }
        UpdateStatus(packName + " paketi kuruluyor (" + ver + ")...");

        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                string profileId = "fabric-" + ver;
                string modsDir = Path.Combine(GetProfileGameDir(profileId), "mods");
                Directory.CreateDirectory(modsDir);

                int ok = 0;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/9.0 (github.com/Abdullaherain0131/AAE-Launcher)");
                    for (int i = 0; i < slugs.Length; i++) {
                        string slug = slugs[i];
                        Dispatcher.BeginInvoke((Action)(() => {
                            if (lblPackStatus != null) lblPackStatus.Text = string.Format("{0} paketi ({1}): {2} indiriliyor ({3}/{4})...", packName, ver, slug, i + 1, slugs.Length);
                        }));
                        try {
                            string url = string.Format(
                                "https://api.modrinth.com/v2/project/{0}/version?loaders=%5B%22fabric%22%5D&game_versions=%5B%22{1}%22%5D",
                                Uri.EscapeDataString(slug), Uri.EscapeDataString(ver)
                            );
                            string json = wc.DownloadString(url);
                            Match mUrl = Regex.Match(json, "\"url\"\\s*:\\s*\"(https://cdn\\.modrinth\\.com/[^\"]+\\.jar)\"");
                            Match mFile = Regex.Match(json, "\"filename\"\\s*:\\s*\"([^\"]+\\.jar)\"");
                            if (mUrl.Success && mFile.Success) {
                                wc.DownloadFile(mUrl.Groups[1].Value, Path.Combine(modsDir, mFile.Groups[1].Value));
                                ok++;
                            }
                        } catch { }
                    }
                }

                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblPackStatus != null) {
                        lblPackStatus.Foreground = AccentGreen;
                        lblPackStatus.Text = string.Format("{0} paketi kuruldu! ({1}/{2} mod -> profiles\\{3}\\mods)", packName, ok, slugs.Length, profileId);
                    }
                    RefreshInstalledModsList();
                    UpdateStatus(packName + " paketi (" + ver + ") başarıyla kuruldu!");
                }));
            } catch (Exception ex) {
                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblPackStatus != null) {
                        lblPackStatus.Foreground = AccentAmber;
                        lblPackStatus.Text = "Paket kurulum hatası: " + ex.Message;
                    }
                }));
            }
        });
    }

    // =========================================================================
    // 3. CUSTOM BACKGROUND & THEME STUDIO
    // =========================================================================
    private Border BuildCustomBackgroundCard() {
        Border card = MakeToolsCard("ÖZEL ARKA PLAN & TEMA STÜDYOSU");
        card.Margin = new Thickness(0, 12, 0, 0);
        StackPanel sp = (StackPanel)card.Child;

        sp.Children.Add(new TextBlock {
            Text = "Kendi resmini veya oyun içi F2 ekran görüntünü başlatıcının arka planı yap.",
            FontSize = 11.8, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 10)
        });

        WrapPanel btns = new WrapPanel();
        Button btnPick = MakeIconActionButton("Resim Seç (.png / .jpg)", BrushFrom("#5B21B6"), Brushes.White, double.NaN, 32);
        btnPick.Margin = new Thickness(0, 0, 8, 6);
        btnPick.Click += (s, e) => {
            OpenFileDialog ofd = new OpenFileDialog {
                Title = "Arka Plan Resmi Seç",
                Filter = "Resim Dosyaları (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
            };
            if (ofd.ShowDialog() == true) {
                customBgPath = ofd.FileName;
                ApplyCustomBackground(customBgPath);
                SaveV4Preferences();
            }
        };

        Button btnF2 = MakeIconActionButton("Son F2 Fotoğrafını Kullan", BrushFrom("#0E4A5C"), AccentCyan, double.NaN, 32);
        btnF2.Margin = new Thickness(0, 0, 8, 6);
        btnF2.Click += (s, e) => {
            string ssDir = Path.Combine(gameDir, "screenshots");
            if (Directory.Exists(ssDir)) {
                string[] files = Directory.GetFiles(ssDir, "*.png");
                if (files.Length > 0) {
                    Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                    customBgPath = files[0];
                    ApplyCustomBackground(customBgPath);
                    SaveV4Preferences();
                    return;
                }
            }
            SetToolsStatus("Henüz F2 ekran görüntüsü bulunamadı.", AccentAmber);
        };

        Button btnReset = MakeIconActionButton("Varsayılana Dön", BrushFrom("#1A233D"), TextSecondary, double.NaN, 32);
        btnReset.Margin = new Thickness(0, 0, 0, 6);
        btnReset.Click += (s, e) => {
            customBgPath = "";
            ApplyCustomBackground("");
            SaveV4Preferences();
        };

        btns.Children.Add(btnPick);
        btns.Children.Add(btnF2);
        btns.Children.Add(btnReset);
        sp.Children.Add(btns);

        lblBgStatus = new TextBlock {
            Text = string.IsNullOrEmpty(customBgPath) ? "Aktif arka plan: Varsayılan koyu cam teması" : "Aktif arka plan: " + Path.GetFileName(customBgPath),
            FontSize = 11.2, Foreground = TextMuted, Margin = new Thickness(0, 4, 0, 0)
        };
        sp.Children.Add(lblBgStatus);
        return card;
    }

    private void ApplyCustomBackground(string path) {
        try {
            if (shellBgImage == null || shellBgScrim == null) return;
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) {
                BitmapSource bmp = LoadBitmapSourceSafe(path);
                if (bmp != null) {
                    shellBgImage.Source = bmp;
                    shellBgImage.Visibility = Visibility.Visible;
                    shellBgScrim.Visibility = Visibility.Visible;
                    if (lblBgStatus != null) lblBgStatus.Text = "Aktif arka plan: " + Path.GetFileName(path);
                    UpdateStatus("Özel arka plan uygulandı.");
                    return;
                }
            }
            shellBgImage.Source = null;
            shellBgImage.Visibility = Visibility.Collapsed;
            shellBgScrim.Visibility = Visibility.Collapsed;
            if (lblBgStatus != null) lblBgStatus.Text = "Aktif arka plan: Varsayılan koyu cam teması";
        } catch { }
    }

    // =========================================================================
    // 4. OPTIONAL DISCORD RICH PRESENCE (Pure C# Named Pipe, Zero External DLLs)
    // =========================================================================
    private void TrySendDiscordRpcAsync(string gameLabel) {
        if (!enableDiscordRpc) return;
        Task.Run(() => {
            try {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", "discord-ipc-0", PipeDirection.InOut)) {
                    pipe.Connect(900);
                    // Opcode 0 = HANDSHAKE
                    SendDiscordIpcFrame(pipe, 0, "{\"v\":1,\"client_id\":\"1324567890123456789\"}");
                    ReadDiscordIpcFrameQuiet(pipe);
                    // Opcode 1 = SET_ACTIVITY
                    long epoch = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                    string safeLabel = (gameLabel ?? "AAE Minecraft").Replace("\"", "");
                    string nonce = Guid.NewGuid().ToString("N");
                    string payload = string.Format(
                        "{{\"cmd\":\"SET_ACTIVITY\",\"args\":{{\"pid\":{0},\"activity\":{{\"details\":\"AAE Launcher ile oynuyor\",\"state\":\"{1}\",\"timestamps\":{{\"start\":{2}}}}}}},\"nonce\":\"{3}\"}}",
                        Process.GetCurrentProcess().Id, safeLabel, epoch, nonce
                    );
                    SendDiscordIpcFrame(pipe, 1, payload);
                    ReadDiscordIpcFrameQuiet(pipe);
                }
            } catch {
                // Silent fail if Discord desktop app is not running
            }
        });
    }

    private static void SendDiscordIpcFrame(Stream s, int opcode, string json) {
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] hdr = new byte[8];
        BitConverter.GetBytes(opcode).CopyTo(hdr, 0);
        BitConverter.GetBytes(body.Length).CopyTo(hdr, 4);
        s.Write(hdr, 0, 8);
        s.Write(body, 0, body.Length);
        s.Flush();
    }

    private static void ReadDiscordIpcFrameQuiet(Stream s) {
        try {
            byte[] hdr = new byte[8];
            int n = s.Read(hdr, 0, 8);
            if (n == 8) {
                int len = BitConverter.ToInt32(hdr, 4);
                if (len > 0 && len < 65536) {
                    byte[] buf = new byte[len];
                    s.Read(buf, 0, len);
                }
            }
        } catch { }
    }

    // =========================================================================
    // 5. DISK & CACHE CLEANER + SESSION SUMMARY
    // =========================================================================
    private Border BuildDiskCleanerCard() {
        Border card = MakeToolsCard("DİSK TEMİZLEYİCİ & OTURUM ÖZETİ");
        card.Margin = new Thickness(0, 12, 0, 0);
        StackPanel sp = (StackPanel)card.Child;

        lblToolsPlaytime = new TextBlock {
            Text = "Toplam Oynama: " + (totalPlayMinutes / 60) + " sa " + (totalPlayMinutes % 60) + " dk  •  Oturum: " + totalSessions,
            FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = AccentCyan, Margin = new Thickness(0, 0, 0, 6)
        };
        sp.Children.Add(lblToolsPlaytime);

        lblDiskCleanStatus = new TextBlock {
            Text = "Eski log ve geçici dosyalar hesaplanıyor...",
            FontSize = 11.8, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 10)
        };
        sp.Children.Add(lblDiskCleanStatus);

        Button btnClean = MakeIconActionButton("Eski Log & Önbellekleri Temizle", BrushFrom("#0F766E"), Brushes.White, double.NaN, 34);
        btnClean.HorizontalAlignment = HorizontalAlignment.Left;
        btnClean.Click += (s, e) => CleanOldLogsAndCache();
        sp.Children.Add(btnClean);

        RefreshDiskCleanEstimate();
        return card;
    }

    private List<string> CollectCleanableFiles() {
        var list = new List<string>();
        try {
            string mainLogs = Path.Combine(gameDir, "logs");
            if (Directory.Exists(mainLogs)) {
                foreach (string f in Directory.GetFiles(mainLogs, "*.log.gz")) list.Add(f);
            }
            string profRoot = Path.Combine(launcherDataDir, "profiles");
            if (Directory.Exists(profRoot)) {
                foreach (string d in Directory.GetDirectories(profRoot)) {
                    string pl = Path.Combine(d, "logs");
                    if (Directory.Exists(pl)) {
                        foreach (string f in Directory.GetFiles(pl, "*.log.gz")) list.Add(f);
                    }
                }
            }
            string tmp = Path.GetTempPath();
            foreach (string f in Directory.GetFiles(tmp, "aae_*.zip")) list.Add(f);
            string errLog = Path.Combine(tmp, "aae_launcher_err.txt");
            if (File.Exists(errLog)) list.Add(errLog);
        } catch { }
        return list;
    }

    private void RefreshDiskCleanEstimate() {
        if (lblDiskCleanStatus == null) return;
        var files = CollectCleanableFiles();
        long bytes = 0;
        foreach (string f in files) {
            try { bytes += new FileInfo(f).Length; } catch { }
        }
        string sizeStr = bytes >= 1048576 ? string.Format("{0:0.0} MB", bytes / 1048576.0) : string.Format("{0:0.0} KB", bytes / 1024.0);
        lblDiskCleanStatus.Text = string.Format("Temizlenebilir {0} eski log / geçici dosya bulundu ({1}). Dünyalarınız ve skinleriniz korunur.", files.Count, sizeStr);
        if (lblToolsPlaytime != null) {
            lblToolsPlaytime.Text = string.Format("Toplam Oynama: {0} sa {1} dk  •  Oturum Sayısı: {2}", totalPlayMinutes / 60, totalPlayMinutes % 60, totalSessions);
        }
    }

    private void CleanOldLogsAndCache() {
        var files = CollectCleanableFiles();
        int removed = 0;
        long freed = 0;
        foreach (string f in files) {
            try {
                long sz = new FileInfo(f).Length;
                File.Delete(f);
                removed++;
                freed += sz;
            } catch { }
        }
        RefreshDiskCleanEstimate();
        string sizeStr = freed >= 1048576 ? string.Format("{0:0.0} MB", freed / 1048576.0) : string.Format("{0:0.0} KB", freed / 1024.0);
        SetToolsStatus(string.Format("Temizlik tamamlandı: {0} dosya silindi ({1} yer açıldı).", removed, sizeStr), AccentGreen);
    }
}
