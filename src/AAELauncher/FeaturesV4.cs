using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

public partial class AAELauncherWindow : Window {
    private const string CurrentLauncherVersion = "4.0.0";
    private static readonly SolidColorBrush AccentRed = BrushFrom("#F43F5E");
    private static readonly SolidColorBrush AccentAmber = BrushFrom("#F59E0B");
    private string githubRepo = "Abdullaherain0131/AAE-Launcher";
    private string uiLanguage = "TR";
    private string uiAccent = "VioletCyan";

    private TextBlock lblHardwareSummary, lblUpdateStatus, lblToolsStatus;
    private TextBox txtGithubRepo;
    private ComboBox cmbWorlds, cmbBackups, cmbPacks, cmbThemeAccent, cmbLang;

    private string V4ConfigPath {
        get { return Path.Combine(launcherDataDir, "aae-v4-config.json"); }
    }

    private void LoadV4Preferences() {
        try {
            if (File.Exists(V4ConfigPath)) {
                string txt = File.ReadAllText(V4ConfigPath, Encoding.UTF8);
                Match mRepo = Regex.Match(txt, "\"githubRepo\"\\s*:\\s*\"([^\"]+)\"");
                if (mRepo.Success) githubRepo = mRepo.Groups[1].Value;
                Match mLang = Regex.Match(txt, "\"language\"\\s*:\\s*\"([^\"]+)\"");
                if (mLang.Success) uiLanguage = mLang.Groups[1].Value;
                Match mAcc = Regex.Match(txt, "\"accent\"\\s*:\\s*\"([^\"]+)\"");
                if (mAcc.Success) uiAccent = mAcc.Groups[1].Value;
            }
            if (txtGithubRepo != null) txtGithubRepo.Text = githubRepo;
            if (cmbLang != null) SelectCombo(cmbLang, uiLanguage);
            if (cmbThemeAccent != null) SelectCombo(cmbThemeAccent, uiAccent);
            ApplyAccentTheme(uiAccent, false);
            DetectHardwareAsync();
            RefreshWorldsAndPacks();
        } catch { }
    }

    private void SaveV4Preferences() {
        try {
            string json = "{\n" +
                "  \"githubRepo\": \"" + githubRepo.Replace("\"", "") + "\",\n" +
                "  \"language\": \"" + uiLanguage + "\",\n" +
                "  \"accent\": \"" + uiAccent + "\"\n" +
                "}\n";
            File.WriteAllText(V4ConfigPath, json, Encoding.UTF8);
        } catch { }
    }

    private void BuildToolsView() {
        viewTools = new Grid { Visibility = Visibility.Collapsed };
        ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        StackPanel root = new StackPanel { Margin = new Thickness(0, 0, 8, 12) };

        // Header
        StackPanel head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(new TextBlock {
            Text = "Araçlar, Yedekleme & GitHub Ekosistemi (v4.0)",
            FontSize = 21, FontWeight = FontWeights.Bold, Foreground = TextPrimary
        });
        head.Children.Add(new TextBlock {
            Text = "Donanım tabanlı otomatik FPS profili, dünya yedekleme, kaynak paketleri, GitHub güncelleme ve ortak kozmetik senkronizasyonu.",
            FontSize = 12.5, Foreground = TextSecondary, Margin = new Thickness(0, 4, 0, 0)
        });
        root.Children.Add(head);

        // 1. Hardware Auto-Profiler Card
        Border hwCard = MakeToolsCard("DONANIMA GÖRE OTOMATİK GRAFİK PROFİLİ");
        StackPanel hwStack = (StackPanel)hwCard.Child;
        lblHardwareSummary = new TextBlock {
            Text = "Donanım algılanıyor (GPU / RAM / CPU)...",
            FontSize = 12.5, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap
        };
        hwStack.Children.Add(lblHardwareSummary);

        WrapPanel hwBtns = new WrapPanel();
        Button btnLow = MakeIconActionButton("Düşük Sistem (Maks. Akıcılık)", BrushFrom("#1E293B"), TextPrimary, double.NaN, 34);
        btnLow.Margin = new Thickness(0, 0, 8, 6);
        btnLow.Click += (s, e) => ApplyHardwareProfile("low");

        Button btnBal = MakeIconActionButton("Dengeli (Önerilen)", BrushFrom("#2B235A"), TextPrimary, double.NaN, 34);
        btnBal.Margin = new Thickness(0, 0, 8, 6);
        btnBal.Click += (s, e) => ApplyHardwareProfile("balanced");

        Button btnMax = MakeIconActionButton("Maksimum FPS (Rekabetçi)", BrushFrom("#0F3D3E"), AccentCyan, double.NaN, 34);
        btnMax.Margin = new Thickness(0, 0, 8, 6);
        btnMax.Click += (s, e) => ApplyHardwareProfile("maxfps");

        hwBtns.Children.Add(btnLow);
        hwBtns.Children.Add(btnBal);
        hwBtns.Children.Add(btnMax);
        hwStack.Children.Add(hwBtns);
        root.Children.Add(hwCard);

        // 2. World Backup & Resource Pack Grid (2 columns)
        Grid twoCol = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        twoCol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left: World Backup & Restore
        Border worldCard = MakeToolsCard("DÜNYA YEDEKLEME & KURTARMA");
        StackPanel wStack = (StackPanel)worldCard.Child;
        wStack.Children.Add(new TextBlock { Text = "Kayıtlı Dünya:", FontSize = 11.5, Foreground = TextMuted });
        cmbWorlds = new ComboBox { Height = 34, Margin = new Thickness(0, 4, 0, 8), Style = (Style)themeDict["ModernComboBox"] };
        wStack.Children.Add(cmbWorlds);

        WrapPanel wBtns = new WrapPanel();
        Button btnBackupWorld = MakeIconActionButton("Yedekle (.zip)", BrushFrom("#5B21B6"), TextPrimary, double.NaN, 32);
        btnBackupWorld.Margin = new Thickness(0, 0, 8, 8);
        btnBackupWorld.Click += (s, e) => BackupSelectedWorld();

        Button btnRefreshW = MakeIconActionButton("Yenile", BrushFrom("#1A233D"), TextSecondary, double.NaN, 32);
        btnRefreshW.Margin = new Thickness(0, 0, 0, 8);
        btnRefreshW.Click += (s, e) => RefreshWorldsAndPacks();
        wBtns.Children.Add(btnBackupWorld);
        wBtns.Children.Add(btnRefreshW);
        wStack.Children.Add(wBtns);

        wStack.Children.Add(new TextBlock { Text = "Mevcut Yedekler:", FontSize = 11.5, Foreground = TextMuted });
        cmbBackups = new ComboBox { Height = 34, Margin = new Thickness(0, 4, 0, 8), Style = (Style)themeDict["ModernComboBox"] };
        wStack.Children.Add(cmbBackups);

        Button btnRestoreWorld = MakeIconActionButton("Seçili Yedeği Geri Yükle", BrushFrom("#12382B"), AccentGreen, double.NaN, 32);
        btnRestoreWorld.Click += (s, e) => RestoreSelectedBackup();
        wStack.Children.Add(btnRestoreWorld);

        Grid.SetColumn(worldCard, 0);
        twoCol.Children.Add(worldCard);

        // Right: Mod & Resource Pack Manager
        Border packCard = MakeToolsCard("MOD & KAYNAK PAKETİ YÖNETİCİSİ");
        StackPanel pStack = (StackPanel)packCard.Child;
        pStack.Children.Add(new TextBlock { Text = "Yüklü Kaynak Paketleri / Modlar:", FontSize = 11.5, Foreground = TextMuted });
        cmbPacks = new ComboBox { Height = 34, Margin = new Thickness(0, 4, 0, 10), Style = (Style)themeDict["ModernComboBox"] };
        pStack.Children.Add(cmbPacks);

        WrapPanel pBtns = new WrapPanel();
        Button btnAddPack = MakeIconActionButton("+ Paket / Mod Ekle", BrushFrom("#0E4A5C"), TextPrimary, double.NaN, 32);
        btnAddPack.Margin = new Thickness(0, 0, 8, 8);
        btnAddPack.Click += (s, e) => AddResourcePackOrMod();

        Button btnDelPack = MakeIconActionButton("Sil", BrushFrom("#4C1D24"), TextPrimary, double.NaN, 32);
        btnDelPack.Margin = new Thickness(0, 0, 8, 8);
        btnDelPack.Click += (s, e) => DeleteSelectedPack();

        Button btnOpenPacks = MakeIconActionButton("Klasörü Aç", BrushFrom("#1A233D"), TextSecondary, double.NaN, 32);
        btnOpenPacks.Margin = new Thickness(0, 0, 0, 8);
        btnOpenPacks.Click += (s, e) => {
            string rp = Path.Combine(gameDir, "resourcepacks");
            Directory.CreateDirectory(rp);
            try { Process.Start("explorer.exe", rp); } catch { }
        };
        pBtns.Children.Add(btnAddPack);
        pBtns.Children.Add(btnDelPack);
        pBtns.Children.Add(btnOpenPacks);
        pStack.Children.Add(pBtns);

        // Theme & Language Mini Row inside right card
        pStack.Children.Add(new TextBlock { Text = "Tema Vurgu Rengi & Dil:", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(0, 6, 0, 4) });
        StackPanel tlRow = new StackPanel { Orientation = Orientation.Horizontal };
        cmbThemeAccent = new ComboBox { Width = 148, Height = 32, Margin = new Thickness(0, 0, 8, 0), Style = (Style)themeDict["ModernComboBox"] };
        cmbThemeAccent.Items.Add("VioletCyan");
        cmbThemeAccent.Items.Add("Emerald");
        cmbThemeAccent.Items.Add("Crimson");
        cmbThemeAccent.SelectionChanged += (s, e) => {
            if (cmbThemeAccent.SelectedItem != null) {
                uiAccent = cmbThemeAccent.SelectedItem.ToString();
                ApplyAccentTheme(uiAccent, true);
                SaveV4Preferences();
            }
        };
        cmbLang = new ComboBox { Width = 78, Height = 32, Style = (Style)themeDict["ModernComboBox"] };
        cmbLang.Items.Add("TR");
        cmbLang.Items.Add("EN");
        cmbLang.SelectionChanged += (s, e) => {
            if (cmbLang.SelectedItem != null) {
                uiLanguage = cmbLang.SelectedItem.ToString();
                SaveV4Preferences();
                SetToolsStatus(uiLanguage == "EN" ? "Language preference saved: EN" : "Dil tercihi kaydedildi: TR", AccentCyan);
            }
        };
        tlRow.Children.Add(cmbThemeAccent);
        tlRow.Children.Add(cmbLang);
        pStack.Children.Add(tlRow);

        Grid.SetColumn(packCard, 2);
        twoCol.Children.Add(packCard);
        root.Children.Add(twoCol);

        // 3. GitHub Auto-Updater & Shared Cosmetics Card
        Border ghCard = MakeToolsCard("GITHUB OTOMATİK GÜNCELLEYİCİ & ORTAK SKIN/PELERİN SUNUCUSU");
        ghCard.Margin = new Thickness(0, 12, 0, 0);
        StackPanel ghStack = (StackPanel)ghCard.Child;

        StackPanel repoRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        repoRow.Children.Add(new TextBlock {
            Text = "GitHub Repo (kullanıcı/repo):", FontSize = 12, Foreground = TextSecondary,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
        });
        txtGithubRepo = new TextBox {
            Width = 290, Height = 32, Text = githubRepo,
            Background = BrushFrom("#0D1324"), Foreground = TextPrimary, BorderBrush = BrushFrom("#2A3960"),
            Padding = new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center
        };
        Button btnSaveRepo = MakeIconActionButton("Kaydet", BrushFrom("#1A233D"), TextPrimary, double.NaN, 32);
        btnSaveRepo.Margin = new Thickness(8, 0, 0, 0);
        btnSaveRepo.Click += (s, e) => {
            githubRepo = txtGithubRepo.Text.Trim();
            SaveV4Preferences();
            SetToolsStatus("GitHub deposu kaydedildi: " + githubRepo, AccentGreen);
        };
        repoRow.Children.Add(txtGithubRepo);
        repoRow.Children.Add(btnSaveRepo);
        ghStack.Children.Add(repoRow);

        WrapPanel ghBtns = new WrapPanel();
        Button btnCheckUpd = MakeIconActionButton("GitHub Güncellemelerini Kontrol Et", BrushFrom("#5B21B6"), TextPrimary, double.NaN, 34);
        btnCheckUpd.Margin = new Thickness(0, 0, 8, 6);
        btnCheckUpd.Click += (s, e) => CheckGitHubUpdatesAsync();

        Button btnSyncCos = MakeIconActionButton("Ortak AAE Pelerin/Skin Senkronize Et", BrushFrom("#0E4A5C"), AccentCyan, double.NaN, 34);
        btnSyncCos.Margin = new Thickness(0, 0, 8, 6);
        btnSyncCos.Click += (s, e) => SyncSharedCosmeticsAsync();

        Button btnOpenRepo = MakeIconActionButton("GitHub Sayfasını Aç", BrushFrom("#1A233D"), TextSecondary, double.NaN, 34);
        btnOpenRepo.Margin = new Thickness(0, 0, 0, 6);
        btnOpenRepo.Click += (s, e) => {
            try { Process.Start("https://github.com/" + githubRepo); } catch { }
        };
        ghBtns.Children.Add(btnCheckUpd);
        ghBtns.Children.Add(btnSyncCos);
        ghBtns.Children.Add(btnOpenRepo);
        ghStack.Children.Add(ghBtns);

        lblUpdateStatus = new TextBlock {
            Text = "Mevcut sürüm: v" + CurrentLauncherVersion + "  •  Delta güncelleme ve ortak kozmetik hazır.",
            FontSize = 12, Foreground = TextSecondary, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap
        };
        ghStack.Children.Add(lblUpdateStatus);
        root.Children.Add(ghCard);

        lblToolsStatus = new TextBlock {
            Text = "", FontSize = 12, Foreground = AccentGreen, Margin = new Thickness(4, 10, 0, 0)
        };
        root.Children.Add(lblToolsStatus);

        sv.Content = root;
        viewTools.Children.Add(sv);
        contentHost.Children.Add(viewTools);
    }

    private Border MakeToolsCard(string title) {
        Border card = new Border {
            Background = BgCard,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16)
        };
        StackPanel sp = new StackPanel();
        sp.Children.Add(new TextBlock {
            Text = title, FontSize = 10.5, FontWeight = FontWeights.Bold,
            Foreground = AccentCyan, Margin = new Thickness(0, 0, 0, 10)
        });
        card.Child = sp;
        return card;
    }

    private void SetToolsStatus(string msg, Brush color) {
        if (lblToolsStatus != null) {
            lblToolsStatus.Foreground = color;
            lblToolsStatus.Text = msg;
        }
        UpdateStatus(msg);
    }

    // 1. Hardware Auto-Profiler
    private void DetectHardwareAsync() {
        Task.Run(() => {
            string gpu = "Bilinmeyen GPU";
            long ramGb = 0;
            int cores = Environment.ProcessorCount;
            try {
                using (var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController")) {
                    foreach (ManagementObject mo in s.Get()) {
                        string n = (mo["Name"] ?? "").ToString().Trim();
                        if (!string.IsNullOrEmpty(n)) {
                            gpu = n;
                            if (n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) break;
                        }
                    }
                }
            } catch { }
            try {
                using (var s = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem")) {
                    foreach (ManagementObject mo in s.Get()) {
                        long bytes = Convert.ToInt64(mo["TotalPhysicalMemory"]);
                        ramGb = (long)Math.Round(bytes / (1024.0 * 1024.0 * 1024.0));
                    }
                }
            } catch { }

            string rec = (ramGb <= 6 || cores <= 4) ? "Düşük Sistem / Maksimum FPS" : (ramGb >= 16 ? "Dengeli veya Maksimum FPS" : "Dengeli");
            string summary = string.Format("Algılanan Donanım: GPU: {0}  |  RAM: {1} GB  |  CPU: {2} İzlek  •  Önerilen Profil: {3}", gpu, ramGb, cores, rec);
            Dispatcher.Invoke(() => {
                if (lblHardwareSummary != null) lblHardwareSummary.Text = summary;
            });
        });
    }

    private void ApplyHardwareProfile(string profile) {
        try {
            string rd = "6", sd = "5", workers = "2", pMode = "immediate", gpuCull = "true", shadowCache = "true";
            if (profile == "low") { rd = "5"; sd = "4"; workers = "2"; }
            else if (profile == "balanced") { rd = "8"; sd = "6"; workers = Math.Max(2, Environment.ProcessorCount / 2).ToString(); }
            else if (profile == "maxfps") { rd = "6"; sd = "5"; workers = Math.Max(2, Environment.ProcessorCount / 2).ToString(); }

            WriteKvUpdates(Path.Combine(gameDir, "horizon-graphics.txt"), new Dictionary<string, string> {
                { "presentMode", pMode },
                { "workers", workers },
                { "gpuCulling", gpuCull },
                { "shadowCache", shadowCache },
                { "caveCulling", "true" },
                { "chunkUpdates", "1" },
                { "uploadBudgetKiB", profile == "low" ? "4096" : "8192" }
            });
            WriteKvUpdates(Path.Combine(gameDir, "options.txt"), new Dictionary<string, string> {
                { "renderDistance", rd },
                { "simulationDistance", sd },
                { "enableVsync", "false" },
                { "syncChunkWrites", "false" },
                { "chunkSectionFadeInTime", "0.0" },
                { "maxFps", "260" }
            });
            LoadRealSettingsIntoUI();
            SetToolsStatus("Grafik profili uygulandı (" + profile.ToUpperInvariant() + " — Render:" + rd + ", Workers:" + workers + ").", AccentGreen);
        } catch (Exception ex) {
            SetToolsStatus("Profil uygulanamadı: " + ex.Message, AccentRed);
        }
    }

    // 2. World Backup & Resource Pack Manager
    private void RefreshWorldsAndPacks() {
        try {
            string savesDir = Path.Combine(gameDir, "saves");
            string backupsDir = Path.Combine(gameDir, "aae-backups");
            string packsDir = Path.Combine(gameDir, "resourcepacks");
            Directory.CreateDirectory(savesDir);
            Directory.CreateDirectory(backupsDir);
            Directory.CreateDirectory(packsDir);

            if (cmbWorlds != null) {
                cmbWorlds.Items.Clear();
                foreach (string d in Directory.GetDirectories(savesDir)) cmbWorlds.Items.Add(Path.GetFileName(d));
                if (cmbWorlds.Items.Count > 0) cmbWorlds.SelectedIndex = 0;
            }
            if (cmbBackups != null) {
                cmbBackups.Items.Clear();
                foreach (string f in Directory.GetFiles(backupsDir, "*.zip")) cmbBackups.Items.Add(Path.GetFileName(f));
                if (cmbBackups.Items.Count > 0) cmbBackups.SelectedIndex = cmbBackups.Items.Count - 1;
            }
            if (cmbPacks != null) {
                cmbPacks.Items.Clear();
                foreach (string f in Directory.GetFiles(packsDir)) cmbPacks.Items.Add(Path.GetFileName(f));
                foreach (string d in Directory.GetDirectories(packsDir)) cmbPacks.Items.Add(Path.GetFileName(d));
                if (cmbPacks.Items.Count > 0) cmbPacks.SelectedIndex = 0;
            }
        } catch { }
    }

    private void BackupSelectedWorld() {
        if (cmbWorlds == null || cmbWorlds.SelectedItem == null) {
            SetToolsStatus("Yedeklenecek kayıtlı dünya bulunamadı.", AccentAmber);
            return;
        }
        try {
            string worldName = cmbWorlds.SelectedItem.ToString();
            string src = Path.Combine(gameDir, "saves", worldName);
            string backupsDir = Path.Combine(gameDir, "aae-backups");
            Directory.CreateDirectory(backupsDir);
            string zipName = worldName + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".zip";
            string dst = Path.Combine(backupsDir, zipName);
            ZipFile.CreateFromDirectory(src, dst, CompressionLevel.Fastest, false);
            RefreshWorldsAndPacks();
            SetToolsStatus("Dünya yedeklendi: " + zipName, AccentGreen);
        } catch (Exception ex) {
            SetToolsStatus("Yedekleme hatası: " + ex.Message, AccentRed);
        }
    }

    private void RestoreSelectedBackup() {
        if (cmbBackups == null || cmbBackups.SelectedItem == null) {
            SetToolsStatus("Geri yüklenecek yedek seçilmedi.", AccentAmber);
            return;
        }
        try {
            string zipName = cmbBackups.SelectedItem.ToString();
            string zipPath = Path.Combine(gameDir, "aae-backups", zipName);
            string worldName = Regex.Replace(Path.GetFileNameWithoutExtension(zipName), @"_\d{8}_\d{6}$", "") + "_Restored";
            string dst = Path.Combine(gameDir, "saves", worldName);
            if (Directory.Exists(dst)) Directory.Delete(dst, true);
            ZipFile.ExtractToDirectory(zipPath, dst);
            RefreshWorldsAndPacks();
            SetToolsStatus("Dünya geri yüklendi: " + worldName, AccentGreen);
        } catch (Exception ex) {
            SetToolsStatus("Geri yükleme hatası: " + ex.Message, AccentRed);
        }
    }

    private void AddResourcePackOrMod() {
        OpenFileDialog ofd = new OpenFileDialog {
            Title = "Kaynak Paketi veya Mod Seç (.zip / .jar)",
            Filter = "Minecraft Paketleri (*.zip;*.jar)|*.zip;*.jar|Tüm Dosyalar (*.*)|*.*"
        };
        if (ofd.ShowDialog() == true) {
            try {
                string targetSub = ofd.FileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) ? "mods" : "resourcepacks";
                string dir = Path.Combine(gameDir, targetSub);
                Directory.CreateDirectory(dir);
                File.Copy(ofd.FileName, Path.Combine(dir, Path.GetFileName(ofd.FileName)), true);
                RefreshWorldsAndPacks();
                SetToolsStatus("Eklendi (" + targetSub + "): " + Path.GetFileName(ofd.FileName), AccentGreen);
            } catch (Exception ex) {
                SetToolsStatus("Ekleme hatası: " + ex.Message, AccentRed);
            }
        }
    }

    private void DeleteSelectedPack() {
        if (cmbPacks == null || cmbPacks.SelectedItem == null) return;
        try {
            string name = cmbPacks.SelectedItem.ToString();
            string p = Path.Combine(gameDir, "resourcepacks", name);
            if (File.Exists(p)) File.Delete(p);
            else if (Directory.Exists(p)) Directory.Delete(p, true);
            RefreshWorldsAndPacks();
            SetToolsStatus("Paket kaldırıldı: " + name, AccentAmber);
        } catch (Exception ex) {
            SetToolsStatus("Silme hatası: " + ex.Message, AccentRed);
        }
    }

    // 3. Accent Theme Switcher
    private void ApplyAccentTheme(string accent, bool notify) {
        try {
            string hex = "#22D3EE";
            if (accent == "Emerald") hex = "#10B981";
            else if (accent == "Crimson") hex = "#F43F5E";
            Brush b = BrushFrom(hex);
            foreach (var kv in navIndicators) kv.Value.Background = b;
            if (notify) SetToolsStatus("Tema vurgu rengi güncellendi: " + accent, b);
        } catch { }
    }

    // 4. GitHub Auto-Updater & Shared Cosmetics Sync
    private void CheckGitHubUpdatesAsync() {
        string repo = (txtGithubRepo != null ? txtGithubRepo.Text.Trim() : githubRepo);
        if (string.IsNullOrEmpty(repo) || !repo.Contains("/")) {
            SetToolsStatus("Geçerli bir GitHub deposu girin (örn: kullanici/AAE-Launcher).", AccentAmber);
            return;
        }
        lblUpdateStatus.Text = "GitHub Releases kontrol ediliyor (" + repo + ")...";
        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                    string json = wc.DownloadString("https://api.github.com/repos/" + repo + "/releases/latest");
                    Match mTag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                    string latest = mTag.Success ? mTag.Groups[1].Value.TrimStart('v', 'V') : CurrentLauncherVersion;
                    Dispatcher.Invoke(() => {
                        if (string.CompareOrdinal(latest, CurrentLauncherVersion) > 0) {
                            lblUpdateStatus.Foreground = AccentGreen;
                            lblUpdateStatus.Text = "Yeni sürüm bulundu: v" + latest + "! GitHub Releases sayfasından veya Web Installer ile güncelleyebilirsiniz.";
                        } else {
                            lblUpdateStatus.Foreground = AccentCyan;
                            lblUpdateStatus.Text = "Güncelsiniz! (Mevcut: v" + CurrentLauncherVersion + " / GitHub: v" + latest + ")";
                        }
                    });
                }
            } catch (Exception ex) {
                Dispatcher.Invoke(new Action(() => {
                    lblUpdateStatus.Foreground = AccentAmber;
                    lblUpdateStatus.Text = "GitHub sürüm bilgisi alınamadı (repo henüz yayınlanmamış olabilir): " + ex.Message;
                }));
            }
        });
    }

    private void SyncSharedCosmeticsAsync() {
        string repo = (txtGithubRepo != null ? txtGithubRepo.Text.Trim() : githubRepo);
        lblUpdateStatus.Text = "Ortak AAE pelerin/skin kataloğu senkronize ediliyor...";
        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                string rawBase = "https://raw.githubusercontent.com/" + repo + "/main/cosmetics/";
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                    string reg = wc.DownloadString(rawBase + "registry.json");
                    int count = 0;
                    foreach (Match m in Regex.Matches(reg, "\"file\"\\s*:\\s*\"([^\"]+)\"")) {
                        string rel = m.Groups[1].Value;
                        string dst = Path.Combine(gameDir, rel.Replace('/', '\\'));
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        wc.DownloadFile(rawBase + rel, dst);
                        count++;
                    }
                    Dispatcher.Invoke(() => {
                        lblUpdateStatus.Foreground = AccentGreen;
                        lblUpdateStatus.Text = "Ortak AAE kozmetikleri senkronize edildi (" + count + " dosya).";
                    });
                }
            } catch (Exception ex) {
                Dispatcher.Invoke(new Action(() => {
                    lblUpdateStatus.Foreground = AccentAmber;
                    lblUpdateStatus.Text = "Kozmetik senkronizasyonu (repo push sonrası aktif olur): " + ex.Message;
                }));
            }
        });
    }

    // 5. Crash Helper (monitors game exit & summarizes latest.log in Turkish)
    private void AttachCrashHelper(Process gameProc, string player) {
        Task.Run(() => {
            try {
                gameProc.WaitForExit();
                int code = gameProc.ExitCode;
                if (code != 0) {
                    string logPath = Path.Combine(gameDir, @"logs\latest.log");
                    string tail = "Log dosyası bulunamadı.";
                    if (File.Exists(logPath)) {
                        string[] lines = File.ReadAllLines(logPath);
                        int start = Math.Max(0, lines.Length - 25);
                        StringBuilder sb = new StringBuilder();
                        for (int i = start; i < lines.Length; i++) sb.AppendLine(lines[i]);
                        tail = sb.ToString();
                    }
                    string hint = "Oyun beklenmedik şekilde kapandı (Çıkış Kodu: " + code + ").";
                    if (tail.IndexOf("vulkan", StringComparison.OrdinalIgnoreCase) >= 0) hint += "\nÖneri: GPU sürücüsünü güncelleyin veya Ayarlar'dan presentMode=fifo deneyin.";
                    else if (tail.IndexOf("OutOfMemory", StringComparison.OrdinalIgnoreCase) >= 0) hint += "\nÖneri: Araçlar sekmesinden 'Düşük Sistem' profilini seçin.";

                    Dispatcher.Invoke(() => {
                        WindowState = WindowState.Normal;
                        Activate();
                        MessageBoxResult res = MessageBox.Show(
                            hint + "\n\nSon Log Özeti:\n" + tail + "\n\nLog panoya kopyalansın mı?",
                            "AAE Çökme Raporlayıcı (Crash Helper)",
                            MessageBoxButton.YesNo, MessageBoxImage.Warning
                        );
                        if (res == MessageBoxResult.Yes) {
                            try { Clipboard.SetText(tail); } catch { }
                        }
                    });
                } else {
                    Dispatcher.Invoke(() => {
                        WindowState = WindowState.Normal;
                        UpdateStatus("Oyun temiz kapatıldı (Oyuncu: " + player + ").");
                    });
                }
            } catch { }
        });
    }
}
