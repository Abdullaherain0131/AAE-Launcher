using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

public partial class AAELauncherWindow : Window {
    // =========================================================================
    // v9.0 POWER FEATURES STATE
    // =========================================================================
    private ComboBox cmbModsProfile;
    private TextBox txtModsSearch;
    private StackPanel pnlInstalledModsList;
    private TextBlock lblModsToggleSummary;
    private bool suppressModsProfileEvent = false;

    private TextBlock lblQuickRepairResult;
    private Button btnQuickRepairRun;
    private volatile bool isRepairRunning = false;

    private WinForms.NotifyIcon trayIcon;
    private WinForms.ContextMenu trayMenu;
    private Drawing.Icon trayCustomIcon;
    private bool trayInitialized = false;
    private bool trayBalloonShown = false;
    private bool isTrayExiting = false;

    private class InstalledModRowState {
        public string CurrentPath;
        public string DisplayName;
        public string ProfileLabel;
        public string KindBadge;
        public long FileBytes;
        public bool IsEnabled;
    }

    // =========================================================================
    // 1. MOD AÇ / KAPAT YÖNETİCİSİ (.hmod & .jar <-> .disabled + Arama + Toplu Kontrol)
    // =========================================================================
    private Border BuildInstalledModsToggleCard() {
        Border card = MakeToolsCard("KURULU MODLAR — RUST (.hmod) & JAVA (.jar) AÇ / KAPAT");
        card.Margin = new Thickness(0, 12, 0, 0);
        StackPanel sp = (StackPanel)card.Child;

        sp.Children.Add(new TextBlock {
            Text = "Rust 26.3 (.hmod) ve Java (.jar) modlarını silmeden tek tıkla açıp kapatabilir, arama kutusuyla yüzlerce mod arasında anında bulabilirsin.",
            FontSize = 11.8, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap
        });

        // Toolbar Row 1: Profile filter + Search box + Open Folder + Refresh
        DockPanel toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

        StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Button btnOpenModsDir = MakeIconActionButton("Klasörü Aç", BrushFrom("#1A233D"), TextSecondary, 90, 30);
        btnOpenModsDir.Margin = new Thickness(0, 0, 6, 0);
        btnOpenModsDir.Click += (s, e) => OpenSelectedModsFolder();

        Button btnRefreshMods = MakeIconActionButton("Yenile", BrushFrom("#5B21B6"), Brushes.White, 72, 30);
        btnRefreshMods.Click += (s, e) => RefreshInstalledModsList();

        rightBtns.Children.Add(btnOpenModsDir);
        rightBtns.Children.Add(btnRefreshMods);
        DockPanel.SetDock(rightBtns, Dock.Right);
        toolbar.Children.Add(rightBtns);

        StackPanel leftControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        cmbModsProfile = new ComboBox {
            Width = 195, Height = 30, Margin = new Thickness(0, 0, 8, 0),
            Style = (Style)themeDict["ModernComboBox"]
        };
        cmbModsProfile.SelectionChanged += (s, e) => {
            if (!suppressModsProfileEvent) RefreshInstalledModsList(false);
        };
        leftControls.Children.Add(cmbModsProfile);

        txtModsSearch = new TextBox {
            Width = 175, Height = 30,
            Background = BrushFrom("#0D1324"), Foreground = TextPrimary, BorderBrush = BrushFrom("#2A3960"),
            Padding = new Thickness(8, 4, 8, 4), VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Mod adı ara (örn: appleskin, inventory, sodium)"
        };
        txtModsSearch.TextChanged += (s, e) => RefreshInstalledModsList(false);
        leftControls.Children.Add(txtModsSearch);

        toolbar.Children.Add(leftControls);
        sp.Children.Add(toolbar);

        // Toolbar Row 2: Summary counter + Bulk Enable / Disable All buttons
        DockPanel subBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        StackPanel bulkBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Button btnEnableAll = MakeIconActionButton("Tümünü Aç", BrushFrom("#102F26"), AccentGreen, 90, 26);
        btnEnableAll.Margin = new Thickness(0, 0, 6, 0);
        btnEnableAll.Click += (s, e) => BulkToggleFilteredMods(true);

        Button btnDisableAll = MakeIconActionButton("Tümünü Kapat", BrushFrom("#3B1A24"), AccentRed, 102, 26);
        btnDisableAll.Click += (s, e) => BulkToggleFilteredMods(false);

        bulkBtns.Children.Add(btnEnableAll);
        bulkBtns.Children.Add(btnDisableAll);
        DockPanel.SetDock(bulkBtns, Dock.Right);
        subBar.Children.Add(bulkBtns);

        lblModsToggleSummary = new TextBlock {
            Text = "Modlar taranıyor...",
            FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = AccentCyan,
            VerticalAlignment = VerticalAlignment.Center
        };
        subBar.Children.Add(lblModsToggleSummary);
        sp.Children.Add(subBar);

        // Scrollable list of installed mods (capped height so tab remains neat)
        ScrollViewer listScroll = new ScrollViewer {
            MaxHeight = 250,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        pnlInstalledModsList = new StackPanel();
        listScroll.Content = pnlInstalledModsList;
        sp.Children.Add(listScroll);

        RefreshInstalledModsList();
        return card;
    }

    private void BulkToggleFilteredMods(bool wantEnable) {
        string filter = (cmbModsProfile != null && cmbModsProfile.SelectedItem != null)
            ? cmbModsProfile.SelectedItem.ToString()
            : "Tümü (Aktif & Kurulu Profiller)";
        string query = (txtModsSearch != null ? txtModsSearch.Text.Trim() : "");
        var mods = ScanInstalledMods(filter, query);
        int changed = 0;
        foreach (var m in mods) {
            if (m.IsEnabled == wantEnable) continue;
            try {
                string src = m.CurrentPath;
                string dst = wantEnable
                    ? src.Substring(0, src.Length - ".disabled".Length)
                    : src + ".disabled";
                if (!File.Exists(dst)) {
                    File.Move(src, dst);
                    changed++;
                }
            } catch { }
        }
        RefreshInstalledModsList(false);
        UpdateStatus(changed + " mod " + (wantEnable ? "açıldı." : "kapatıldı."));
    }

    private List<InstalledModRowState> ScanInstalledMods(string filter, string query) {
        var folders = GetTargetModsFolders(filter);
        var mods = new List<InstalledModRowState>();
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Action<string, string, string, bool, string> scanPattern = (modsDir, profileLabel, pattern, enabled, kindBadge) => {
            try {
                foreach (string f in Directory.GetFiles(modsDir, pattern)) {
                    string full = Path.GetFullPath(f);
                    if (!seenFiles.Add(full)) continue;
                    string name = Path.GetFileName(f);
                    string display = name;
                    if (display.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)) display = display.Substring(0, display.Length - 9);
                    if (display.EndsWith(".hmod", StringComparison.OrdinalIgnoreCase)) display = display.Substring(0, display.Length - 5);
                    else if (display.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) display = display.Substring(0, display.Length - 4);

                    if (!string.IsNullOrEmpty(query) && display.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;

                    long sz = 0;
                    try { sz = new FileInfo(f).Length; } catch { }
                    mods.Add(new InstalledModRowState {
                        CurrentPath = f,
                        DisplayName = display,
                        ProfileLabel = profileLabel,
                        KindBadge = kindBadge,
                        FileBytes = sz,
                        IsEnabled = enabled
                    });
                }
            } catch { }
        };

        foreach (var pair in folders) {
            string modsDir = pair.Item1;
            string profileLabel = pair.Item2;
            if (!Directory.Exists(modsDir)) continue;
            scanPattern(modsDir, profileLabel, "*.hmod", true, "Rust .hmod");
            scanPattern(modsDir, profileLabel, "*.hmod.disabled", false, "Rust .hmod");
            scanPattern(modsDir, profileLabel, "*.jar", true, "Java .jar");
            scanPattern(modsDir, profileLabel, "*.jar.disabled", false, "Java .jar");
        }

        mods.Sort((a, b) => {
            int cmp = StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
            return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.ProfileLabel, b.ProfileLabel);
        });
        return mods;
    }

    private void RefreshInstalledModsList() {
        RefreshInstalledModsList(true);
    }

    private void RefreshInstalledModsList(bool reloadProfiles) {
        if (pnlInstalledModsList == null) return;
        if (reloadProfiles) PopulateModsProfileCombo();

        string filter = (cmbModsProfile != null && cmbModsProfile.SelectedItem != null)
            ? cmbModsProfile.SelectedItem.ToString()
            : "Tümü (Aktif & Kurulu Profiller)";
        string query = (txtModsSearch != null ? txtModsSearch.Text.Trim() : "");
        var mods = ScanInstalledMods(filter, query);

        pnlInstalledModsList.Children.Clear();

        if (mods.Count == 0) {
            Border emptyBox = new Border {
                Background = BrushFrom("#0F1526"),
                BorderBrush = BrushFrom("#223055"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 12, 14, 12)
            };
            emptyBox.Child = new TextBlock {
                Text = string.IsNullOrEmpty(query)
                    ? "Bu profilde henüz kurulu mod bulunamadı. Yukarıdan hazır mod paketi kurabilir veya Modrinth'ten mod indirebilirsin."
                    : "'" + query + "' aramasıyla eşleşen mod bulunamadı.",
                FontSize = 11.8, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap
            };
            pnlInstalledModsList.Children.Add(emptyBox);
            if (lblModsToggleSummary != null) lblModsToggleSummary.Text = "0 Mod";
            return;
        }

        Action updateCounter = () => {
            int activeCount = 0;
            int disabledCount = 0;
            foreach (var m in mods) {
                if (m.IsEnabled) activeCount++;
                else disabledCount++;
            }
            if (lblModsToggleSummary != null) {
                string suffix = mods.Count > 80 ? " (ilk 80 gösteriliyor — arama yap)" : "";
                lblModsToggleSummary.Text = string.Format("{0} Aktif  •  {1} Kapalı{2}", activeCount, disabledCount, suffix);
            }
        };

        int maxRender = Math.Min(mods.Count, 80);
        for (int i = 0; i < maxRender; i++) {
            pnlInstalledModsList.Children.Add(CreateInstalledModRow(mods[i], updateCounter));
        }
        updateCounter();
    }

    private void PopulateModsProfileCombo() {
        if (cmbModsProfile == null) return;
        string prev = cmbModsProfile.SelectedItem != null ? cmbModsProfile.SelectedItem.ToString() : null;

        suppressModsProfileEvent = true;
        try {
            cmbModsProfile.Items.Clear();
            cmbModsProfile.Items.Add("Tümü (Aktif & Kurulu Profiller)");

            var addedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string profRoot = Path.Combine(launcherDataDir, "profiles");
            if (Directory.Exists(profRoot)) {
                string[] dirs = Directory.GetDirectories(profRoot);
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                foreach (string d in dirs) {
                    string name = Path.GetFileName(d);
                    if (!string.IsNullOrEmpty(name) && Directory.Exists(Path.Combine(d, "mods")) && addedNames.Add(name)) {
                        cmbModsProfile.Items.Add(name);
                    }
                }
            }
            cmbModsProfile.Items.Add("Genel (horizon)");

            int idx = !string.IsNullOrEmpty(prev) ? cmbModsProfile.Items.IndexOf(prev) : 0;
            cmbModsProfile.SelectedIndex = idx >= 0 ? idx : 0;
        } finally {
            suppressModsProfileEvent = false;
        }
    }

    private List<Tuple<string, string>> GetTargetModsFolders(string filter) {
        var result = new List<Tuple<string, string>>();
        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Action<string, string> addIfExists = (dir, label) => {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try {
                string full = Path.GetFullPath(dir);
                if (seenDirs.Add(full)) result.Add(Tuple.Create(full, label));
            } catch { }
        };

        if (filter == "Genel (horizon)") {
            addIfExists(Path.Combine(gameDir, "mods"), "Genel");
            return result;
        }

        if (!string.IsNullOrEmpty(filter) && !filter.StartsWith("Tümü")) {
            addIfExists(Path.Combine(launcherDataDir, "profiles", filter, "mods"), filter);
            return result;
        }

        // Default: scan active/selected isolated profile first, store version profile, all profiles, and horizon\mods
        if (!string.IsNullOrEmpty(selectedVersionId) && !selectedVersionId.StartsWith("AAE-Rust", StringComparison.OrdinalIgnoreCase)) {
            addIfExists(Path.Combine(launcherDataDir, "profiles", selectedVersionId, "mods"), selectedVersionId);
            if (!selectedVersionId.StartsWith("fabric-", StringComparison.OrdinalIgnoreCase)) {
                string fabVer = "fabric-" + selectedVersionId;
                addIfExists(Path.Combine(launcherDataDir, "profiles", fabVer, "mods"), fabVer);
            }
        }

        if (cmbStoreVersion != null && cmbStoreVersion.SelectedItem != null) {
            string sv = cmbStoreVersion.SelectedItem.ToString();
            if (!string.IsNullOrEmpty(sv) && !sv.StartsWith("AAE-Rust", StringComparison.OrdinalIgnoreCase)) {
                string fabSv = sv.StartsWith("fabric-", StringComparison.OrdinalIgnoreCase) ? sv : "fabric-" + sv;
                addIfExists(Path.Combine(launcherDataDir, "profiles", fabSv, "mods"), fabSv);
                addIfExists(Path.Combine(launcherDataDir, "profiles", sv, "mods"), sv);
            }
        }

        string profRoot = Path.Combine(launcherDataDir, "profiles");
        if (Directory.Exists(profRoot)) {
            try {
                foreach (string d in Directory.GetDirectories(profRoot)) {
                    string name = Path.GetFileName(d);
                    addIfExists(Path.Combine(d, "mods"), name);
                }
            } catch { }
        }

        addIfExists(Path.Combine(gameDir, "mods"), "Genel");
        return result;
    }

    private UIElement CreateInstalledModRow(InstalledModRowState state, Action onStateChanged) {
        Border row = new Border {
            Background = BrushFrom("#0F1526"),
            BorderBrush = BrushFrom("#223055"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 3, 4, 3),
            Opacity = state.IsEnabled ? 1.0 : 0.78
        };

        Grid g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Left: Mod Name + Meta (Profile + File Size)
        StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        TextBlock lblName = new TextBlock {
            Text = state.DisplayName,
            FontSize = 12.6,
            FontWeight = FontWeights.SemiBold,
            Foreground = state.IsEnabled ? TextPrimary : TextMuted,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        TextBlock lblMeta = new TextBlock {
            Text = state.KindBadge + "  •  " + state.ProfileLabel + "  •  " + FormatByteSizeV90(state.FileBytes),
            FontSize = 10.6,
            Foreground = TextMuted,
            Margin = new Thickness(0, 2, 0, 0)
        };
        info.Children.Add(lblName);
        info.Children.Add(lblMeta);
        Grid.SetColumn(info, 0);
        g.Children.Add(info);

        // Middle: Status Pill (Aktif / Kapalı)
        TextBlock lblState = new TextBlock {
            Text = state.IsEnabled ? "Aktif" : "Kapalı",
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = state.IsEnabled ? AccentGreen : TextMuted
        };
        Border stateBadge = new Border {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = state.IsEnabled ? BrushFrom("#102F26") : BrushFrom("#1B223B"),
            BorderBrush = state.IsEnabled ? BrushFrom("#10B981") : BrushFrom("#323F66"),
            BorderThickness = new Thickness(1),
            Child = lblState
        };
        Grid.SetColumn(stateBadge, 1);
        g.Children.Add(stateBadge);

        // Right: Crisp Aç / Kapat Toggle Switch
        ToggleButton tgl = new ToggleButton {
            IsChecked = state.IsEnabled,
            Style = (Style)themeDict["ToggleSwitchStyle"],
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Modu Aç / Kapat"
        };

        bool updatingToggle = false;
        Action<bool> applyToggle = (wantEnable) => {
            if (updatingToggle) return;
            try {
                string srcPath = state.CurrentPath;
                if (!File.Exists(srcPath)) {
                    UpdateStatus("Mod dosyası bulunamadı, liste yenileniyor...");
                    RefreshInstalledModsList(false);
                    return;
                }

                string dstPath;
                if (wantEnable) {
                    if (!srcPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)) return;
                    dstPath = srcPath.Substring(0, srcPath.Length - ".disabled".Length);
                } else {
                    if (srcPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)) return;
                    dstPath = srcPath + ".disabled";
                }

                if (File.Exists(dstPath)) {
                    updatingToggle = true;
                    tgl.IsChecked = state.IsEnabled;
                    updatingToggle = false;
                    UpdateStatus("Aynı isimde başka bir kopya zaten mevcut: " + Path.GetFileName(dstPath));
                    return;
                }

                File.Move(srcPath, dstPath);
                state.CurrentPath = dstPath;
                state.IsEnabled = wantEnable;

                row.Opacity = wantEnable ? 1.0 : 0.78;
                lblName.Foreground = wantEnable ? TextPrimary : TextMuted;
                lblState.Text = wantEnable ? "Aktif" : "Kapalı";
                lblState.Foreground = wantEnable ? AccentGreen : TextMuted;
                stateBadge.Background = wantEnable ? BrushFrom("#102F26") : BrushFrom("#1B223B");
                stateBadge.BorderBrush = wantEnable ? BrushFrom("#10B981") : BrushFrom("#323F66");

                if (onStateChanged != null) onStateChanged();
                UpdateStatus((wantEnable ? "Mod açıldı: " : "Mod kapatıldı: ") + state.DisplayName);
            } catch (Exception ex) {
                updatingToggle = true;
                tgl.IsChecked = state.IsEnabled;
                updatingToggle = false;
                UpdateStatus("Mod değiştirilemedi (oyun açıksa önce kapatın): " + ex.Message);
            }
        };

        tgl.Checked += (s, e) => applyToggle(true);
        tgl.Unchecked += (s, e) => applyToggle(false);

        Grid.SetColumn(tgl, 2);
        g.Children.Add(tgl);

        row.Child = g;
        return row;
    }

    private void OpenSelectedModsFolder() {
        try {
            string filter = (cmbModsProfile != null && cmbModsProfile.SelectedItem != null)
                ? cmbModsProfile.SelectedItem.ToString()
                : "";
            string targetDir;
            if (!string.IsNullOrEmpty(filter) && !filter.StartsWith("Tümü") && filter != "Genel (horizon)") {
                targetDir = Path.Combine(launcherDataDir, "profiles", filter, "mods");
            } else if (!string.IsNullOrEmpty(selectedVersionId) && !selectedVersionId.StartsWith("AAE-Rust", StringComparison.OrdinalIgnoreCase)) {
                string fab = selectedVersionId.StartsWith("fabric-", StringComparison.OrdinalIgnoreCase)
                    ? selectedVersionId
                    : "fabric-" + selectedVersionId;
                string fabMods = Path.Combine(launcherDataDir, "profiles", fab, "mods");
                targetDir = Directory.Exists(fabMods) ? fabMods : Path.Combine(launcherDataDir, "profiles", selectedVersionId, "mods");
            } else {
                targetDir = Path.Combine(gameDir, "mods");
            }
            Directory.CreateDirectory(targetDir);
            Process.Start("explorer.exe", targetDir);
        } catch (Exception ex) {
            UpdateStatus("Mod klasörü açılamadı: " + ex.Message);
        }
    }

    // =========================================================================
    // 2. TEK TIKLA OYUNU ONAR (Safe Quick Repair — Never Touches Saves/Skins/Capes)
    // =========================================================================
    private Border BuildQuickRepairCard() {
        Border card = MakeToolsCard("TEK TIKLA OYUNU ONAR");
        card.Margin = new Thickness(0, 12, 0, 0);
        StackPanel sp = (StackPanel)card.Child;

        sp.Children.Add(new TextBlock {
            Text = "Oyun motorunu (horizon-client.exe) ve options.txt dosyasını doğrular, yarım kalan geçici indirmeleri temizler. Dünyaların (saves), skinlerin ve pelerinlerin asla silinmez.",
            FontSize = 11.8, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap
        });

        btnQuickRepairRun = MakeIconActionButton("Oyunu Kontrol Et ve Onar", BrushFrom("#0E7490"), Brushes.White, double.NaN, 34);
        btnQuickRepairRun.HorizontalAlignment = HorizontalAlignment.Left;
        btnQuickRepairRun.Click += (s, e) => RunQuickRepairAsync();
        sp.Children.Add(btnQuickRepairRun);

        Border resultBox = new Border {
            Background = BrushFrom("#0F1526"),
            BorderBrush = BrushFrom("#223055"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 10, 0, 0)
        };
        lblQuickRepairResult = new TextBlock {
            Text = "Hazır. Oyun açılmıyorsa veya ayarlar bozulduysa tek tıkla kontrol başlatabilirsin.",
            FontSize = 11.6,
            Foreground = TextMuted,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18
        };
        resultBox.Child = lblQuickRepairResult;
        sp.Children.Add(resultBox);

        return card;
    }

    private void RunQuickRepairAsync() {
        if (isRepairRunning) return;
        isRepairRunning = true;

        if (btnQuickRepairRun != null) btnQuickRepairRun.IsEnabled = false;
        if (lblQuickRepairResult != null) {
            lblQuickRepairResult.Foreground = AccentCyan;
            lblQuickRepairResult.Text = "Oyun dosyaları kontrol ediliyor ve geçici kalıntılar taranıyor...";
        }
        UpdateStatus("Tek tıkla oyun onarımı çalışıyor...");

        Task.Run(() => {
            var lines = new List<string>();
            bool hasWarning = false;

            try {
                // 1. Verify horizon-client.exe & game resources
                string rustVer = ResolveSelectedRustVersion();
                if (!string.IsNullOrEmpty(rustVer)) {
                    string verDir = Path.Combine(launcherDataDir, "versions", rustVer);
                    string exePath = Path.Combine(verDir, "horizon-client.exe");
                    string resDir = ResolveResourcesDir(verDir);
                    long exeSize = 0;
                    try { if (File.Exists(exePath)) exeSize = new FileInfo(exePath).Length; } catch { }

                    if (exeSize > 0 && !string.IsNullOrEmpty(resDir)) {
                        lines.Add("✓ Oyun Motoru: horizon-client.exe ve kaynaklar doğrulandı (" + FormatByteSizeV90(exeSize) + ").");
                    } else if (exeSize > 0) {
                        hasWarning = true;
                        lines.Add("⚠ Oyun Motoru: horizon-client.exe mevcut ancak oyun kaynak klasörü eksik görünüyor.");
                    } else {
                        hasWarning = true;
                        lines.Add("✗ Oyun Motoru: horizon-client.exe dosyası bozuk veya eksik.");
                    }
                } else {
                    hasWarning = true;
                    lines.Add("✗ Oyun Motoru: horizon-client.exe bulunamadı. Kurulumu kontrol edin veya Sürümler sekmesinden Java sürümü seçin.");
                }

                // Ensure core folders exist without modifying user data
                try {
                    Directory.CreateDirectory(gameDir);
                    Directory.CreateDirectory(Path.Combine(gameDir, "saves"));
                    Directory.CreateDirectory(Path.Combine(gameDir, "skins"));
                    Directory.CreateDirectory(Path.Combine(gameDir, "capes"));
                    Directory.CreateDirectory(Path.Combine(gameDir, "mods"));
                } catch { }

                // 2. Verify and repair options.txt (main gameDir + any existing profiles)
                int totalFixedLines = 0;
                int checkedOptionFiles = 0;
                bool optionsIoError = false;

                var optionTargets = new List<string>();
                optionTargets.Add(Path.Combine(gameDir, "options.txt"));
                string profRoot = Path.Combine(launcherDataDir, "profiles");
                if (Directory.Exists(profRoot)) {
                    try {
                        foreach (string d in Directory.GetDirectories(profRoot)) {
                            string pOpt = Path.Combine(d, "options.txt");
                            if (File.Exists(pOpt)) optionTargets.Add(pOpt);
                        }
                    } catch { }
                }

                foreach (string optPath in optionTargets) {
                    int fixedCount;
                    bool existed;
                    if (RepairOptionsTxtFile(optPath, out fixedCount, out existed)) {
                        if (existed) checkedOptionFiles++;
                        totalFixedLines += fixedCount;
                    } else {
                        optionsIoError = true;
                    }
                }

                if (optionsIoError) {
                    hasWarning = true;
                    lines.Add("⚠ Ayar Dosyası (options.txt): Bazı dosyalar kilitli (oyun açıksa önce kapatın).");
                } else if (totalFixedLines > 0) {
                    lines.Add("✓ Ayar Dosyası (options.txt): " + totalFixedLines + " bozuk/hatalı satır temizlenip onarıldı.");
                } else if (checkedOptionFiles > 0) {
                    lines.Add("✓ Ayar Dosyası (options.txt): Tüm ayar satırları temiz ve sağlıklı.");
                } else {
                    lines.Add("✓ Ayar Dosyası (options.txt): Henüz oluşturulmamış (ilk açılışta otomatik oluşur).");
                }

                // 3. Clean broken partial downloads & temp files (NEVER touching saves/, skins/, or capes/)
                int cleanedCount = 0;
                long freedBytes = 0;
                string[] partialPatterns = new[] { "*.tmp", "*.part", "*.partial", "*.crdownload" };

                foreach (string pat in partialPatterns) {
                    cleanedCount += CleanTempPattern(gameDir, pat, ref freedBytes);
                    cleanedCount += CleanTempPattern(launcherDataDir, pat, ref freedBytes);
                }

                // Stale launcher update leftovers
                foreach (string staleName in new[] { "AAE-Launcher.exe.old", "AAE-Launcher.exe.new" }) {
                    string p = Path.Combine(baseDir, staleName);
                    cleanedCount += SafeDeleteRepairFile(p, ref freedBytes);
                }

                // Interrupted AAE downloads in Windows Temp
                string winTemp = Path.GetTempPath();
                foreach (string pat in new[] { "aae_temurin_jdk_*.zip", "aae_*.tmp", "aae_*.part", "aae_launcher_err.txt" }) {
                    cleanedCount += CleanTempPattern(winTemp, pat, ref freedBytes);
                }

                // Broken / partial ViaProxy download
                string vpDir = Path.Combine(launcherDataDir, "viaproxy");
                if (Directory.Exists(vpDir)) {
                    foreach (string pat in partialPatterns) {
                        cleanedCount += CleanTempPattern(vpDir, pat, ref freedBytes);
                    }
                    string vpJar = Path.Combine(vpDir, "ViaProxy.jar");
                    try {
                        if (File.Exists(vpJar) && new FileInfo(vpJar).Length < 100000) {
                            cleanedCount += SafeDeleteRepairFile(vpJar, ref freedBytes);
                        }
                    } catch { }
                }

                // Broken 0-byte or partial downloads inside minecraft versions/libraries/assets indexes/runtime
                string mcRoot = Path.Combine(launcherDataDir, "minecraft");
                foreach (string sub in new[] { "versions", "libraries", @"assets\indexes", "runtime" }) {
                    string subDir = Path.Combine(mcRoot, sub);
                    if (!Directory.Exists(subDir)) continue;
                    cleanedCount += CleanBrokenDownloadsRecursive(subDir, ref freedBytes);
                }

                if (cleanedCount > 0) {
                    lines.Add(string.Format("✓ Yarım Kalan / Geçici Dosyalar: {0} bozuk dosya temizlendi ({1} yer açıldı).", cleanedCount, FormatByteSizeV90(freedBytes)));
                } else {
                    lines.Add("✓ Yarım Kalan / Geçici Dosyalar: Bozuk veya yarım kalmış indirme bulunmadı.");
                }

                lines.Add("✓ Koruma Garantisi: saves (dünyalar), skins ve capes klasörlerine dokunulmadı.");
            } catch (Exception ex) {
                hasWarning = true;
                lines.Add("✗ Onarım sırasında beklenmeyen hata: " + ex.Message);
            }

            string report = string.Join("\n", lines.ToArray());
            Dispatcher.BeginInvoke((Action)(() => {
                isRepairRunning = false;
                if (btnQuickRepairRun != null) btnQuickRepairRun.IsEnabled = true;
                if (lblQuickRepairResult != null) {
                    lblQuickRepairResult.Foreground = hasWarning ? AccentAmber : AccentGreen;
                    lblQuickRepairResult.Text = report;
                }
                SetToolsStatus(
                    hasWarning ? "Oyun kontrolü tamamlandı (dikkat gerektiren öğe var)." : "Oyun dosyaları doğrulandı ve temizlendi!",
                    hasWarning ? AccentAmber : AccentGreen
                );
            }));
        });
    }

    private static bool RepairOptionsTxtFile(string path, out int fixedCount, out bool existed) {
        fixedCount = 0;
        existed = false;
        try {
            if (!File.Exists(path)) return true;
            existed = true;

            byte[] raw = File.ReadAllBytes(path);
            bool hasUtf8Bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
            string text = Encoding.UTF8.GetString(raw, hasUtf8Bom ? 3 : 0, hasUtf8Bom ? raw.Length - 3 : raw.Length);
            string[] rawLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            var cleanLines = new List<string>();
            bool needsWrite = hasUtf8Bom;

            foreach (string rawLine in rawLines) {
                if (string.IsNullOrWhiteSpace(rawLine)) continue;

                if (IsOptionsLineCorrupt(rawLine)) {
                    fixedCount++;
                    needsWrite = true;
                    continue;
                }

                int colon = rawLine.IndexOf(':');
                string key = rawLine.Substring(0, colon).Trim();
                string val = rawLine.Substring(colon + 1);
                string trimmedVal = val.Trim();

                // Repair obviously broken numeric values that cause startup crashes
                if (key.Equals("renderDistance", StringComparison.OrdinalIgnoreCase)) {
                    int rd;
                    if (!int.TryParse(trimmedVal, out rd) || rd < 2 || rd > 64) {
                        val = "8";
                        fixedCount++;
                        needsWrite = true;
                    }
                } else if (key.Equals("simulationDistance", StringComparison.OrdinalIgnoreCase)) {
                    int sd;
                    if (!int.TryParse(trimmedVal, out sd) || sd < 2 || sd > 64) {
                        val = "6";
                        fixedCount++;
                        needsWrite = true;
                    }
                } else if (key.Equals("maxFps", StringComparison.OrdinalIgnoreCase)) {
                    int fps;
                    if (!int.TryParse(trimmedVal, out fps) || fps < 10) {
                        val = "260";
                        fixedCount++;
                        needsWrite = true;
                    }
                } else if (key.Equals("gamma", StringComparison.OrdinalIgnoreCase)) {
                    double gm;
                    if (!double.TryParse(trimmedVal, NumberStyles.Float, CultureInfo.InvariantCulture, out gm) || double.IsNaN(gm) || double.IsInfinity(gm) || gm < 0.0) {
                        val = "1.0";
                        fixedCount++;
                        needsWrite = true;
                    }
                }

                cleanLines.Add(key + ":" + val);
            }

            if (needsWrite) {
                File.WriteAllLines(path, cleanLines.ToArray(), new UTF8Encoding(false));
            }
            return true;
        } catch {
            return false;
        }
    }

    private static bool IsOptionsLineCorrupt(string line) {
        if (string.IsNullOrEmpty(line)) return true;
        for (int i = 0; i < line.Length; i++) {
            char c = line[i];
            if (c == '\0' || c == '\uFFFD' || (c < 32 && c != '\t')) return true;
        }
        int colon = line.IndexOf(':');
        if (colon <= 0) return true;
        string key = line.Substring(0, colon).Trim();
        if (key.Length == 0 || key.Length > 128) return true;
        for (int i = 0; i < key.Length; i++) {
            char c = key[i];
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
                      c == '_' || c == '.' || c == '-' || c == '/';
            if (!ok) return true;
        }
        return false;
    }

    private static bool IsProtectedUserPath(string fullPath) {
        if (string.IsNullOrEmpty(fullPath)) return true;
        string normalized = fullPath.Replace('/', '\\');
        string[] parts = normalized.Split('\\');
        foreach (string part in parts) {
            if (part.Equals("saves", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("skins", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("capes", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("screenshots", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("aae-backups", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("resourcepacks", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("shaderpacks", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("mods", StringComparison.OrdinalIgnoreCase)) {
                return true;
            }
        }
        return false;
    }

    private static int SafeDeleteRepairFile(string filePath, ref long freedBytes) {
        try {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return 0;
            if (IsProtectedUserPath(filePath)) return 0;
            long sz = new FileInfo(filePath).Length;
            File.Delete(filePath);
            freedBytes += sz;
            return 1;
        } catch {
            return 0;
        }
    }

    private static int CleanTempPattern(string dir, string pattern, ref long freedBytes) {
        int removed = 0;
        try {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;
            if (IsProtectedUserPath(dir)) return 0;
            foreach (string f in Directory.GetFiles(dir, pattern, SearchOption.TopDirectoryOnly)) {
                removed += SafeDeleteRepairFile(f, ref freedBytes);
            }
        } catch { }
        return removed;
    }

    private static int CleanBrokenDownloadsRecursive(string rootDir, ref long freedBytes) {
        int removed = 0;
        try {
            if (!Directory.Exists(rootDir) || IsProtectedUserPath(rootDir)) return 0;
            foreach (string f in Directory.GetFiles(rootDir, "*", SearchOption.AllDirectories)) {
                if (IsProtectedUserPath(f)) continue;
                try {
                    string lower = f.ToLowerInvariant();
                    bool isPartial = lower.EndsWith(".tmp") || lower.EndsWith(".part") || lower.EndsWith(".partial") || lower.EndsWith(".crdownload");
                    bool isEmptyDownload = (lower.EndsWith(".jar") || lower.EndsWith(".json")) && new FileInfo(f).Length == 0;
                    if (isPartial || isEmptyDownload) {
                        removed += SafeDeleteRepairFile(f, ref freedBytes);
                    }
                } catch { }
            }
        } catch { }
        return removed;
    }

    // =========================================================================
    // 3. SİSTEM TEPSİSİ (TRAY) DESTEĞİ (Lightweight System.Windows.Forms.NotifyIcon)
    // =========================================================================
    private void InitSystemTraySupport() {
        if (trayInitialized) return;
        trayInitialized = true;
        isTrayExiting = false;

        try {
            trayMenu = new WinForms.ContextMenu();

            WinForms.MenuItem miShow = new WinForms.MenuItem("AAE Launcher'ı Göster");
            miShow.DefaultItem = true;
            miShow.Click += (s, e) => Dispatcher.BeginInvoke((Action)(() => RestoreFromSystemTray()));

            WinForms.MenuItem miPlay = new WinForms.MenuItem("Hemen Oyna");
            miPlay.Click += (s, e) => Dispatcher.BeginInvoke((Action)(() => LaunchSelectedVersion(null, false)));

            WinForms.MenuItem miSep = new WinForms.MenuItem("-");

            WinForms.MenuItem miExit = new WinForms.MenuItem("Çıkış");
            miExit.Click += (s, e) => Dispatcher.BeginInvoke((Action)(() => {
                isTrayExiting = true;
                CleanupSystemTray();
                Close();
            }));

            trayMenu.MenuItems.Add(miShow);
            trayMenu.MenuItems.Add(miPlay);
            trayMenu.MenuItems.Add(miSep);
            trayMenu.MenuItems.Add(miExit);

            trayIcon = new WinForms.NotifyIcon {
                Icon = LoadTrayIconSafe(),
                Text = "AAE Launcher",
                ContextMenu = trayMenu,
                Visible = false
            };

            trayIcon.DoubleClick += (s, e) => Dispatcher.BeginInvoke((Action)(() => RestoreFromSystemTray()));
            trayIcon.MouseClick += (s, e) => {
                if (e.Button == WinForms.MouseButtons.Left) {
                    Dispatcher.BeginInvoke((Action)(() => RestoreFromSystemTray()));
                }
            };

            StateChanged += OnWindowStateChangedForTray;
            Closed += OnWindowClosedCleanupTray;
        } catch {
            // Silently disable tray icon if Windows notification area is unavailable
            CleanupSystemTray();
        }
    }

    private void CleanupSystemTray() {
        isTrayExiting = true;
        trayInitialized = false;
        try { StateChanged -= OnWindowStateChangedForTray; } catch { }
        try { Closed -= OnWindowClosedCleanupTray; } catch { }

        try {
            if (trayIcon != null) {
                trayIcon.Visible = false;
                trayIcon.ContextMenu = null;
                trayIcon.Dispose();
                trayIcon = null;
            }
        } catch { }

        try {
            if (trayMenu != null) {
                trayMenu.Dispose();
                trayMenu = null;
            }
        } catch { }

        try {
            if (trayCustomIcon != null) {
                trayCustomIcon.Dispose();
                trayCustomIcon = null;
            }
        } catch { }
    }

    private void OnWindowClosedCleanupTray(object sender, EventArgs e) {
        CleanupSystemTray();
    }

    private void OnWindowStateChangedForTray(object sender, EventArgs e) {
        if (isTrayExiting || trayIcon == null) return;
        if (WindowState == WindowState.Minimized) {
            Dispatcher.BeginInvoke((Action)(() => HideToSystemTray()));
        } else if (WindowState == WindowState.Normal || WindowState == WindowState.Maximized) {
            Dispatcher.BeginInvoke((Action)(() => {
                try {
                    if (!IsVisible) Show();
                    ShowInTaskbar = true;
                    if (trayIcon != null) trayIcon.Visible = false;
                } catch { }
            }));
        }
    }

    private void HideToSystemTray() {
        if (isTrayExiting || trayIcon == null || WindowState != WindowState.Minimized) return;
        try {
            trayIcon.Visible = true;
            ShowInTaskbar = false;
            Hide();
            if (!trayBalloonShown) {
                trayBalloonShown = true;
                try {
                    trayIcon.ShowBalloonTip(
                        2200,
                        "AAE Launcher",
                        "Sistem tepsisine küçültüldü. Geri açmak için simgeye tıklayın.",
                        WinForms.ToolTipIcon.Info
                    );
                } catch { }
            }
        } catch { }
    }

    private void RestoreFromSystemTray() {
        try {
            ShowInTaskbar = true;
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
            if (trayIcon != null) trayIcon.Visible = false;
        } catch { }
    }

    private Drawing.Icon LoadTrayIconSafe() {
        try {
            string icoPath = Path.Combine(baseDir, "AAE.ico");
            if (File.Exists(icoPath)) {
                trayCustomIcon = new Drawing.Icon(icoPath);
                return trayCustomIcon;
            }
        } catch { }

        try {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath)) {
                Drawing.Icon extracted = Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null) {
                    trayCustomIcon = extracted;
                    return trayCustomIcon;
                }
            }
        } catch { }

        return Drawing.SystemIcons.Application;
    }

    private static string FormatByteSizeV90(long bytes) {
        if (bytes >= 1048576) return string.Format("{0:0.0} MB", bytes / 1048576.0);
        if (bytes >= 1024) return string.Format("{0:0.0} KB", bytes / 1024.0);
        return bytes + " B";
    }
}
