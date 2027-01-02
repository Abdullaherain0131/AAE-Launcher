using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class AAELauncherWindow : Window {
    private Grid viewStore;
    private TextBox txtModrinthQuery;
    private ComboBox cmbStoreCategory, cmbStoreVersion;
    private StackPanel pnlStoreResults;
    private TextBlock lblStoreStatus, lblStatsSummary, lblJavaStatus;
    private WrapPanel pnlScreenshots;
    private ComboBox cmbJavaRam;
    private int javaRamGb = 4;

    private int totalSessions = 0;
    private int totalPlayMinutes = 0;
    private string lastPlayedSummary = "Henüz kayıt yok";

    private string StatsPath {
        get { return Path.Combine(launcherDataDir, "aae-stats.json"); }
    }

    // =========================================================================
    // ISOLATED PROFILES (INSTANCES) — ZERO MOD CONFLICTS BETWEEN VERSIONS
    // =========================================================================
    private string GetProfileGameDir(string verId) {
        if (string.IsNullOrEmpty(verId) || verId.StartsWith("AAE-Rust")) {
            return gameDir;
        }
        string profDir = Path.Combine(launcherDataDir, "profiles", verId);
        Directory.CreateDirectory(profDir);
        Directory.CreateDirectory(Path.Combine(profDir, "mods"));
        Directory.CreateDirectory(Path.Combine(profDir, "resourcepacks"));
        Directory.CreateDirectory(Path.Combine(profDir, "shaderpacks"));
        Directory.CreateDirectory(Path.Combine(profDir, "saves"));
        Directory.CreateDirectory(Path.Combine(profDir, "screenshots"));
        return profDir;
    }

    // =========================================================================
    // OFFICIAL ECLIPSE ADOPTIUM TEMURIN AUTO-JAVA INSTALLER (JDK 8 / 17 / 21)
    // =========================================================================
    private static int GetRequiredJavaMajor(string verId) {
        if (string.IsNullOrEmpty(verId)) return 21;
        string v = verId.Replace("fabric-", "");
        if (v.StartsWith("1.8") || v.StartsWith("1.12")) return 8;
        if (v.StartsWith("1.16") || v.StartsWith("1.17") || v.StartsWith("1.18") || v.StartsWith("1.19") || v.StartsWith("1.20.1") || v.StartsWith("1.20.4")) return 17;
        return 21;
    }

    private string FindJavaForMajor(int major) {
        string rtDir = Path.Combine(launcherDataDir, @"minecraft\runtime\jdk-" + major);
        if (Directory.Exists(rtDir)) {
            foreach (string f in Directory.GetFiles(rtDir, "javaw.exe", SearchOption.AllDirectories)) return f;
        }
        string anyRt = Path.Combine(launcherDataDir, @"minecraft\runtime");
        if (Directory.Exists(anyRt)) {
            if (major == 25) {
                foreach (string f in Directory.GetFiles(anyRt, "javaw.exe", SearchOption.AllDirectories)) {
                    if (f.IndexOf("jdk-25", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        f.IndexOf("java-runtime-epsilon", StringComparison.OrdinalIgnoreCase) >= 0) return f;
                }
            } else if (major == 21) {
                foreach (string f in Directory.GetFiles(anyRt, "javaw.exe", SearchOption.AllDirectories)) {
                    if (f.IndexOf("jdk-21", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        f.IndexOf("java-runtime-delta", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        f.IndexOf("java-runtime-epsilon", StringComparison.OrdinalIgnoreCase) >= 0) return f;
                }
            } else if (major == 17) {
                foreach (string f in Directory.GetFiles(anyRt, "javaw.exe", SearchOption.AllDirectories)) {
                    if (f.IndexOf("jdk-17", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        f.IndexOf("jdk-21", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        f.IndexOf("java-runtime-gamma", StringComparison.OrdinalIgnoreCase) >= 0) return f;
                }
            }
        }
        // Fallback to system PATH only for Java 17..21 (never return Java 8/17/21 for Java 25!)
        if (major >= 17 && major <= 21) return FindJavaExecutable();
        return null;
    }

    private string EnsureOfficialJavaBlocking(int major, Action<string> progressCb) {
        string existing = FindJavaForMajor(major);
        if (!string.IsNullOrEmpty(existing) && File.Exists(existing)) return existing;

        try {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string rtRoot = Path.Combine(launcherDataDir, @"minecraft\runtime");
            string targetDir = Path.Combine(rtRoot, "jdk-" + major);
            Directory.CreateDirectory(rtRoot);
            string zipPath = Path.Combine(Path.GetTempPath(), "aae_temurin_jdk_" + major + ".zip");

            if (progressCb != null) progressCb("Resmi Eclipse Adoptium Java " + major + " indiriliyor (tek seferlik)...");
            string url = string.Format(
                "https://api.adoptium.net/v3/binary/latest/{0}/ga/windows/x64/jdk/hotspot/normal/eclipse?project=jdk",
                major
            );

            using (WebClient wc = new WebClient()) {
                wc.Headers.Add("User-Agent", "AAE-Launcher/9.0");
                wc.DownloadFile(url, zipPath);
            }

            if (progressCb != null) progressCb("Resmi Java " + major + " arşivden çıkarılıyor...");
            if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
            Directory.CreateDirectory(targetDir);
            ZipFile.ExtractToDirectory(zipPath, targetDir);
            try { File.Delete(zipPath); } catch { }

            string found = FindJavaForMajor(major);
            if (!string.IsNullOrEmpty(found)) {
                if (progressCb != null) progressCb("Resmi Java " + major + " başarıyla kuruldu!");
                Dispatcher.BeginInvoke((Action)(() => RefreshJavaStatusLabel()));
                return found;
            }
        } catch (Exception ex) {
            if (progressCb != null) progressCb("Resmi Java " + major + " indirilemedi: " + ex.Message);
        }
        return FindJavaExecutable();
    }

    private void InstallOfficialJavaAsync(int major) {
        UpdateStatus("Resmi Java " + major + " indiriliyor...");
        if (lblJavaStatus != null) lblJavaStatus.Text = "Resmi Adoptium Java " + major + " indiriliyor, lütfen bekleyin...";
        Task.Run(() => {
            string exe = EnsureOfficialJavaBlocking(major, msg => Dispatcher.BeginInvoke((Action)(() => {
                UpdateStatus(msg);
                if (lblJavaStatus != null) lblJavaStatus.Text = msg;
            })));
            Dispatcher.BeginInvoke((Action)(() => {
                RefreshJavaStatusLabel();
                if (!string.IsNullOrEmpty(exe)) UpdateStatus("Resmi Java " + major + " kullanıma hazır!");
            }));
        });
    }

    private void RefreshJavaStatusLabel() {
        if (lblJavaStatus == null) return;
        bool j8 = !string.IsNullOrEmpty(FindJavaForMajor(8));
        bool j17 = !string.IsNullOrEmpty(FindJavaForMajor(17));
        bool j21 = !string.IsNullOrEmpty(FindJavaForMajor(21));
        lblJavaStatus.Text = string.Format(
            "Java 21 (1.20.5+): {0}  •  Java 17 (1.17–1.20): {1}  •  Java 8 (1.8.9 / 1.12.2): {2}",
            j21 ? "Kurulu" : "Otomatik İndirilir",
            j17 ? "Kurulu" : "Otomatik İndirilir",
            j8 ? "Kurulu" : "Otomatik İndirilir"
        );
    }

    // =========================================================================
    // PLAYTIME & SESSION STATISTICS TRACKING
    // =========================================================================
    private void LoadPlaytimeStats() {
        try {
            if (File.Exists(StatsPath)) {
                string txt = File.ReadAllText(StatsPath, Encoding.UTF8);
                Match mS = Regex.Match(txt, "\"sessions\"\\s*:\\s*(\\d+)");
                if (mS.Success) int.TryParse(mS.Groups[1].Value, out totalSessions);
                Match mM = Regex.Match(txt, "\"minutes\"\\s*:\\s*(\\d+)");
                if (mM.Success) int.TryParse(mM.Groups[1].Value, out totalPlayMinutes);
                Match mL = Regex.Match(txt, "\"lastPlayed\"\\s*:\\s*\"([^\"]+)\"");
                if (mL.Success) lastPlayedSummary = mL.Groups[1].Value;
            }
            UpdateStatsLabel();
        } catch { }
    }

    private void SavePlaytimeStats() {
        try {
            string json = "{\n" +
                "  \"sessions\": " + totalSessions + ",\n" +
                "  \"minutes\": " + totalPlayMinutes + ",\n" +
                "  \"lastPlayed\": \"" + lastPlayedSummary.Replace("\"", "") + "\"\n" +
                "}\n";
            File.WriteAllText(StatsPath, json, Encoding.UTF8);
            Dispatcher.BeginInvoke((Action)(() => UpdateStatsLabel()));
        } catch { }
    }

    private void UpdateStatsLabel() {
        if (lblStatsSummary == null) return;
        int hrs = totalPlayMinutes / 60;
        int mins = totalPlayMinutes % 60;
        lblStatsSummary.Text = string.Format(
            "Toplam Oynama: {0} sa {1} dk  •  Oturum Sayısı: {2}  •  Son Oyun: {3}",
            hrs, mins, totalSessions, lastPlayedSummary
        );
    }

    private void TrackGameSession(Process proc, string label) {
        if (proc == null) return;
        DateTime startUtc = DateTime.UtcNow;
        totalSessions++;
        lastPlayedSummary = label + " (" + DateTime.Now.ToString("dd.MM HH:mm") + ")";
        SavePlaytimeStats();

        Task.Run(() => {
            try {
                proc.WaitForExit();
                int elapsedMin = Math.Max(1, (int)Math.Round((DateTime.UtcNow - startUtc).TotalMinutes));
                totalPlayMinutes += elapsedMin;
                SavePlaytimeStats();
                Dispatcher.BeginInvoke((Action)(() => RefreshScreenshotsGallery()));
            } catch { }
        });
    }

    // =========================================================================
    // VIEW 7: MODRINTH STORE, SCREENSHOT GALLERY & OFFICIAL JAVA MANAGER
    // =========================================================================
    private void BuildStoreAndGalleryView() {
        viewStore = new Grid { Visibility = Visibility.Collapsed };
        ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        StackPanel root = new StackPanel { Margin = new Thickness(0, 0, 8, 12) };

        StackPanel head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(new TextBlock {
            Text = "MODLAR & GALERİ",
            FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextPrimary
        });
        head.Children.Add(new TextBlock {
            Text = "Tek tıkla mod paketi kur, kurulu modları açıp kapat ve ekran görüntülerini yönet.",
            FontSize = 12, Foreground = TextSecondary, Margin = new Thickness(0, 3, 0, 0)
        });
        root.Children.Add(head);

        // 0. One-Click Curated Modpacks ("AAE Hazır Paketler")
        root.Children.Add(BuildCuratedModpacksCard());

        // 1. Live Modrinth Store Card
        Border storeCard = MakeToolsCard("MODRİNTH MAĞAZA");
        StackPanel sStack = (StackPanel)storeCard.Child;

        WrapPanel searchRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        txtModrinthQuery = new TextBox {
            Width = 225, Height = 32, Text = "sodium",
            Style = (Style)themeDict["ModernTextBox"], VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 6)
        };
        cmbStoreCategory = new ComboBox { Width = 155, Height = 32, Margin = new Thickness(0, 0, 8, 6), Style = (Style)themeDict["ModernComboBox"] };
        cmbStoreCategory.Items.Add("Modlar (Fabric)");
        cmbStoreCategory.Items.Add("Shader Paketleri");
        cmbStoreCategory.Items.Add("Kaynak Paketleri");
        cmbStoreCategory.SelectedIndex = 0;

        cmbStoreVersion = new ComboBox { Width = 120, Height = 32, Margin = new Thickness(0, 0, 8, 6), Style = (Style)themeDict["ModernComboBox"] };
        foreach (string v in new[] { "1.21.4", "1.21.1", "1.20.4", "1.20.1", "1.19.4", "1.16.5", "AAE-Rust-26.3" }) {
            cmbStoreVersion.Items.Add(v);
        }
        cmbStoreVersion.SelectedIndex = 0;

        Button btnSearch = MakeIconActionButton("Modrinth'te Ara", BrushFrom("#7C3AED"), Brushes.White, 130, 32);
        btnSearch.Margin = new Thickness(0, 0, 8, 6);
        btnSearch.Click += (s, e) => SearchModrinthAsync();

        Button btnE4mc = MakeIconActionButton("+ Dünya Paylaş (e4mc)", BrushFrom("#0E7490"), Brushes.White, double.NaN, 32);
        btnE4mc.Margin = new Thickness(0, 0, 0, 6);
        btnE4mc.Click += (s, e) => InstallModrinthProjectAsync("e4mc", "e4mc (Portsuz Dünya Paylaşımı)", "mod");

        searchRow.Children.Add(txtModrinthQuery);
        searchRow.Children.Add(cmbStoreCategory);
        searchRow.Children.Add(cmbStoreVersion);
        searchRow.Children.Add(btnSearch);
        searchRow.Children.Add(btnE4mc);
        sStack.Children.Add(searchRow);

        lblStoreStatus = new TextBlock {
            Text = "Örnek aramalar: sodium, iris, bsl, faithful, xaero, appleskin...",
            FontSize = 11.5, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 8)
        };
        sStack.Children.Add(lblStoreStatus);

        pnlStoreResults = new StackPanel();
        sStack.Children.Add(pnlStoreResults);
        root.Children.Add(storeCard);

        // 1.5 Installed Mods Toggle Manager (FeaturesV90.cs)
        root.Children.Add(BuildInstalledModsToggleCard());

        // 2. Official Java Manager Card
        Border javaCard = MakeToolsCard("OTOMATİK JAVA YÖNETİCİSİ");
        javaCard.Margin = new Thickness(0, 12, 0, 0);
        StackPanel jStack = (StackPanel)javaCard.Child;
        lblJavaStatus = new TextBlock {
            Text = "Java durumu kontrol ediliyor...", FontSize = 12, Foreground = TextSecondary,
            Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap
        };
        jStack.Children.Add(lblJavaStatus);

        WrapPanel jBtns = new WrapPanel();
        Button btnJ21 = MakeIconActionButton("Java 21 Kur (1.20.5+)", BrushFrom("#10B981"), Brushes.White, double.NaN, 32);
        btnJ21.Margin = new Thickness(0, 0, 8, 6);
        btnJ21.Click += (s, e) => InstallOfficialJavaAsync(21);

        Button btnJ17 = MakeIconActionButton("Java 17 Kur (1.17–1.20.4)", BrushFrom("#1A233D"), TextPrimary, double.NaN, 32);
        btnJ17.Margin = new Thickness(0, 0, 8, 6);
        btnJ17.Click += (s, e) => InstallOfficialJavaAsync(17);

        Button btnJ8 = MakeIconActionButton("Java 8 Kur (1.8.9 / 1.12.2)", BrushFrom("#1A233D"), TextPrimary, double.NaN, 32);
        btnJ8.Margin = new Thickness(0, 0, 0, 6);
        btnJ8.Click += (s, e) => InstallOfficialJavaAsync(8);

        jBtns.Children.Add(btnJ21);
        jBtns.Children.Add(btnJ17);
        jBtns.Children.Add(btnJ8);
        jStack.Children.Add(jBtns);
        root.Children.Add(javaCard);

        // 3. Stats & Screenshot Gallery Card
        Border galCard = MakeToolsCard("OYNAMA SÜRESİ & EKRAN GÖRÜNTÜLERİ");
        galCard.Margin = new Thickness(0, 12, 0, 0);
        StackPanel galStack = (StackPanel)galCard.Child;

        DockPanel statTop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        lblStatsSummary = new TextBlock {
            Text = "Toplam Oynama: 0 sa 0 dk", FontSize = 12.5, FontWeight = FontWeights.SemiBold,
            Foreground = AccentCyan, VerticalAlignment = VerticalAlignment.Center
        };
        Button btnRefGal = MakeIconActionButton("Galeriyi Yenile", BrushFrom("#1A233D"), TextSecondary, 115, 28);
        btnRefGal.Click += (s, e) => RefreshScreenshotsGallery();
        DockPanel.SetDock(btnRefGal, Dock.Right);
        statTop.Children.Add(btnRefGal);
        statTop.Children.Add(lblStatsSummary);
        galStack.Children.Add(statTop);

        pnlScreenshots = new WrapPanel();
        galStack.Children.Add(pnlScreenshots);
        root.Children.Add(galCard);

        sv.Content = root;
        viewStore.Children.Add(sv);
        contentHost.Children.Add(viewStore);

        RefreshJavaStatusLabel();
        LoadPlaytimeStats();
        RefreshScreenshotsGallery();
    }

    private void SearchModrinthAsync() {
        string q = (txtModrinthQuery != null ? txtModrinthQuery.Text.Trim() : "");
        string catText = (cmbStoreCategory != null && cmbStoreCategory.SelectedItem != null) ? cmbStoreCategory.SelectedItem.ToString() : "Modlar (Fabric)";
        string pType = catText.Contains("Shader") ? "shader" : (catText.Contains("Kaynak") ? "resourcepack" : "mod");
        lblStoreStatus.Text = "Modrinth aranıyor: '" + q + "'...";
        pnlStoreResults.Children.Clear();

        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                string facets = Uri.EscapeDataString("[[\"project_type:" + pType + "\"]]");
                string url = "https://api.modrinth.com/v2/search?limit=8&query=" + Uri.EscapeDataString(q) + "&facets=" + facets;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/9.0 (github.com/Abdullaherain0131/AAE-Launcher)");
                    string json = wc.DownloadString(url);

                    var hits = new List<Tuple<string, string, string, string>>();
                    foreach (Match hm in Regex.Matches(json, "\"slug\"\\s*:\\s*\"([^\"]+)\"[^\\}]*?\"title\"\\s*:\\s*\"([^\"]+)\"[^\\}]*?\"description\"\\s*:\\s*\"([^\"]*)\"[^\\}]*?\"downloads\"\\s*:\\s*(\\d+)")) {
                        hits.Add(Tuple.Create(
                            hm.Groups[1].Value,
                            Regex.Unescape(hm.Groups[2].Value),
                            Regex.Unescape(hm.Groups[3].Value),
                            hm.Groups[4].Value
                        ));
                    }

                    Dispatcher.Invoke(() => {
                        pnlStoreResults.Children.Clear();
                        if (hits.Count == 0) {
                            lblStoreStatus.Text = "Sonuç bulunamadı. Farklı bir anahtar kelime deneyin.";
                            return;
                        }
                        lblStoreStatus.Text = hits.Count + " sonuç bulundu (tıklayıp tek tıkla kurabilirsiniz):";
                        foreach (var h in hits) {
                            Border row = new Border {
                                Background = BrushFrom("#0F1526"), BorderBrush = BrushFrom("#223055"),
                                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                                Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 3, 0, 3)
                            };
                            Grid g = new Grid();
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                            StackPanel info = new StackPanel();
                            info.Children.Add(new TextBlock {
                                Text = h.Item2 + "  (" + h.Item4 + " indirme)",
                                FontSize = 13, FontWeight = FontWeights.Bold, Foreground = TextPrimary
                            });
                            info.Children.Add(new TextBlock {
                                Text = h.Item3, FontSize = 11.2, Foreground = TextMuted,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            });
                            Grid.SetColumn(info, 0);
                            g.Children.Add(info);

                            string slug = h.Item1, title = h.Item2, pt = pType;
                            Button btnGet = MakeIconActionButton("Tek Tıkla Kur", BrushFrom("#10B981"), Brushes.White, 118, 30);
                            btnGet.Margin = new Thickness(10, 0, 0, 0);
                            btnGet.Click += (s2, e2) => InstallModrinthProjectAsync(slug, title, pt);
                            Grid.SetColumn(btnGet, 1);
                            g.Children.Add(btnGet);

                            row.Child = g;
                            pnlStoreResults.Children.Add(row);
                        }
                    });
                }
            } catch (Exception ex) {
                Dispatcher.Invoke(() => lblStoreStatus.Text = "Modrinth arama hatası: " + ex.Message);
            }
        });
    }

    private void InstallModrinthProjectAsync(string slug, string title, string pType) {
        string targetVer = (cmbStoreVersion != null && cmbStoreVersion.SelectedItem != null) ? cmbStoreVersion.SelectedItem.ToString() : "1.21.4";
        lblStoreStatus.Text = title + " indiriliyor (" + targetVer + ")...";

        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                string mcVerForApi = targetVer.StartsWith("AAE-Rust") ? "1.21.4" : targetVer;
                string apiUrl = "https://api.modrinth.com/v2/project/" + Uri.EscapeDataString(slug) + "/version";
                if (pType == "mod") {
                    apiUrl += "?loaders=%5B%22fabric%22%5D&game_versions=%5B%22" + Uri.EscapeDataString(mcVerForApi) + "%22%5D";
                } else {
                    apiUrl += "?game_versions=%5B%22" + Uri.EscapeDataString(mcVerForApi) + "%22%5D";
                }

                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/9.0 (github.com/Abdullaherain0131/AAE-Launcher)");
                    string verJson = wc.DownloadString(apiUrl);
                    if (verJson.Trim() == "[]") {
                        // Fallback without version filter for universal resource packs / shaders
                        verJson = wc.DownloadString("https://api.modrinth.com/v2/project/" + Uri.EscapeDataString(slug) + "/version");
                    }
                    Match mUrl = Regex.Match(verJson, "\"url\"\\s*:\\s*\"(https://cdn\\.modrinth\\.com/[^\"]+)\"");
                    Match mFile = Regex.Match(verJson, "\"filename\"\\s*:\\s*\"([^\"]+)\"");
                    if (!mUrl.Success || !mFile.Success) throw new Exception("Bu sürüm için uyumlu dosya bulunamadı.");

                    string subFolder = (pType == "shader") ? "shaderpacks" : ((pType == "resourcepack") ? "resourcepacks" : "mods");
                    string baseTarget = targetVer.StartsWith("AAE-Rust") ? gameDir : GetProfileGameDir("fabric-" + targetVer);
                    string dstDir = Path.Combine(baseTarget, subFolder);
                    Directory.CreateDirectory(dstDir);
                    string dstPath = Path.Combine(dstDir, mFile.Groups[1].Value);
                    wc.DownloadFile(mUrl.Groups[1].Value, dstPath);

                    Dispatcher.Invoke(() => {
                        lblStoreStatus.Foreground = AccentGreen;
                        lblStoreStatus.Text = title + " kuruldu -> " + subFolder + "\\" + mFile.Groups[1].Value;
                        UpdateStatus(title + " (" + targetVer + ") başarıyla kuruldu!");
                        if (pType == "mod") RefreshInstalledModsList();
                    });
                }
            } catch (Exception ex) {
                Dispatcher.Invoke(() => {
                    lblStoreStatus.Foreground = AccentAmber;
                    lblStoreStatus.Text = title + " kurulamadı: " + ex.Message;
                });
            }
        });
    }

    private void RefreshScreenshotsGallery() {
        if (pnlScreenshots == null) return;
        pnlScreenshots.Children.Clear();
        string ssDir = Path.Combine(gameDir, "screenshots");
        Directory.CreateDirectory(ssDir);

        string[] files = Directory.GetFiles(ssDir, "*.png");
        Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));

        if (files.Length == 0) {
            pnlScreenshots.Children.Add(new TextBlock {
                Text = "Henüz ekran görüntüsü yok. Oyunda F2 ile çektiklerin burada görünür.",
                FontSize = 11.5, Foreground = TextMuted
            });
            return;
        }

        int shown = 0;
        foreach (string f in files) {
            if (shown >= 8) break;
            shown++;
            string filePath = f;
            Border tile = new Border {
                Width = 178, Background = BrushFrom("#0F1526"), BorderBrush = BrushFrom("#223055"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6), Margin = new Thickness(0, 0, 8, 8)
            };
            StackPanel sp = new StackPanel();
            try {
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.DecodePixelWidth = 220;
                bi.UriSource = new Uri(filePath, UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                sp.Children.Add(new Image { Source = bi, Height = 96, Stretch = Stretch.UniformToFill });
            } catch { }
            sp.Children.Add(new TextBlock {
                Text = Path.GetFileName(filePath), FontSize = 10.5, Foreground = TextSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 4)
            });
            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            Button bOpen = MakeIconActionButton("Aç", BrushFrom("#1A233D"), TextPrimary, 50, 24);
            bOpen.Click += (s, e) => { try { Process.Start(filePath); } catch { } };
            Button bCopy = MakeIconActionButton("Kopyala", BrushFrom("#5B21B6"), Brushes.White, 64, 24);
            bCopy.Margin = new Thickness(4, 0, 0, 0);
            bCopy.Click += (s, e) => {
                try {
                    BitmapImage bi = new BitmapImage(new Uri(filePath, UriKind.Absolute));
                    Clipboard.SetImage(bi);
                    UpdateStatus("Ekran görüntüsü panoya kopyalandı!");
                } catch { }
            };
            Button bDel = MakeIconActionButton("Sil", BrushFrom("#4C1D24"), Brushes.White, 42, 24);
            bDel.Margin = new Thickness(4, 0, 0, 0);
            bDel.Click += (s, e) => {
                try { File.Delete(filePath); RefreshScreenshotsGallery(); } catch { }
            };
            btns.Children.Add(bOpen);
            btns.Children.Add(bCopy);
            btns.Children.Add(bDel);
            sp.Children.Add(btns);
            tile.Child = sp;
            pnlScreenshots.Children.Add(tile);
        }
    }

    // Helper mapping Turkish Present Mode display labels <-> technical horizon-graphics.txt values
    private static string PresentModeToTurkish(string raw) {
        if (raw == "fifo") return "VSync (Ekran Hz Sabit)";
        if (raw == "mailbox") return "Dengeli (Yırtılmasız)";
        if (raw == "auto") return "Otomatik";
        return "Sınırsız FPS (Hz Kilidi Yok)";
    }

    private static string TurkishToPresentMode(string ui) {
        if (string.IsNullOrEmpty(ui)) return "immediate";
        if (ui.StartsWith("VSync")) return "fifo";
        if (ui.StartsWith("Dengeli")) return "mailbox";
        if (ui.StartsWith("Otomatik")) return "auto";
        return "immediate";
    }
}
