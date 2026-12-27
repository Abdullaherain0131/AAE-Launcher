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

public partial class AAELauncherWindow : Window {
    // =========================================================================
    // v10.0.0 — AUTOMATIC RUST 26.4.1 ENGINE INSTALLER + CLOUDFLARE COSMETICS
    // =========================================================================
    private const string DefaultCosmeticsWorkerUrl = "https://aae-cosmetics.abdullahasimersin.workers.dev";
    private const string RustNightlyZipUrl = "https://github.com/horizon-rust/horizon/releases/download/nightly/horizon-windows-x64.zip";

    private string cosmeticsWorkerUrl = DefaultCosmeticsWorkerUrl;
    private volatile bool isRustEngineInstalling = false;

    private Border rustInstallBanner;
    private TextBlock lblRustInstallStatus;
    private ProgressBar prgRustInstall;

    private void ReportRustInstallProgress(string msg, int pct, Brush color) {
        Dispatcher.BeginInvoke((Action)(() => {
            if (rustInstallBanner != null) {
                rustInstallBanner.Visibility = Visibility.Visible;
            }
            if (lblRustInstallStatus != null) {
                lblRustInstallStatus.Text = msg;
                if (color != null) lblRustInstallStatus.Foreground = color;
            }
            if (prgRustInstall != null && pct >= 0) {
                prgRustInstall.Visibility = Visibility.Visible;
                prgRustInstall.Value = Math.Max(0, Math.Min(100, pct));
            }
            SetVerStatus(msg, pct >= 0 ? pct : 0);
            UpdateStatus(msg);
        }));
    }

    private Border BuildRustAutoInstallBanner() {
        rustInstallBanner = new Border {
            Visibility = Visibility.Collapsed,
            CornerRadius = new CornerRadius(12),
            BorderBrush = BrushFrom("#0EA5E9"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 12)
        };
        rustInstallBanner.Background = new LinearGradientBrush(
            Color.FromRgb(12, 28, 52),
            Color.FromRgb(16, 22, 48),
            new Point(0, 0), new Point(1, 0)
        );

        StackPanel sp = new StackPanel();
        lblRustInstallStatus = new TextBlock {
            Text = "AAE Rust Oyun Motoru hazırlanıyor...",
            FontSize = 12.2,
            FontWeight = FontWeights.SemiBold,
            Foreground = AccentCyan,
            TextWrapping = TextWrapping.Wrap
        };
        sp.Children.Add(lblRustInstallStatus);

        prgRustInstall = new ProgressBar {
            Minimum = 0, Maximum = 100, Value = 0, Height = 7,
            Margin = new Thickness(0, 8, 0, 0),
            Style = (Style)themeDict["ModernProgressBar"]
        };
        sp.Children.Add(prgRustInstall);

        rustInstallBanner.Child = sp;
        return rustInstallBanner;
    }

    /// <summary>
    /// Automatically downloads & prepares the latest Horizon Rust game engine (26.4.1+)
    /// on ANY Windows PC without requiring Microsoft login or any CMD windows.
    /// </summary>
    private void EnsureAndInstallRustEngineAsync(bool forceUpgrade, bool autoLaunchAfter, string pendingServerAddress, bool pendingNetBoost) {
        if (isRustEngineInstalling) {
            UpdateStatus("AAE Rust oyun motoru zaten indiriliyor, lütfen bitmesini bekleyin...");
            return;
        }
        isRustEngineInstalling = true;

        Task.Run(() => {
            string tempZip = Path.Combine(Path.GetTempPath(), "aae_rust_nightly_" + Guid.NewGuid().ToString("N") + ".zip");
            try {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                ServicePointManager.DefaultConnectionLimit = 16;

                string verFolderName = "nightly-latest-aae";
                string verDir = Path.Combine(launcherDataDir, "versions", verFolderName);
                string exePath = Path.Combine(verDir, "horizon-client.exe");
                string prepExe = Path.Combine(verDir, "horizon-prepare.exe");

                // STEP 1: Download & extract latest Horizon Rust engine zip (if missing or forceUpgrade)
                if (forceUpgrade || !File.Exists(exePath) || !File.Exists(prepExe)) {
                    ReportRustInstallProgress("1/5: AAE Rust Oyun Motoru indiriliyor (%0)...", 2, AccentCyan);

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(RustNightlyZipUrl);
                    req.UserAgent = "AAE-Launcher/" + CurrentLauncherVersion;
                    req.AllowAutoRedirect = true;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream src = resp.GetResponseStream())
                    using (FileStream dst = new FileStream(tempZip, FileMode.Create, FileAccess.Write, FileShare.None)) {
                        long totalBytes = resp.ContentLength;
                        byte[] buf = new byte[65536];
                        long downloaded = 0;
                        int lastPct = -1;
                        int read;
                        while ((read = src.Read(buf, 0, buf.Length)) > 0) {
                            dst.Write(buf, 0, read);
                            downloaded += read;
                            if (totalBytes > 0) {
                                int pct = (int)((downloaded * 100L) / totalBytes);
                                if (pct != lastPct && (pct % 2 == 0 || pct == 100)) {
                                    lastPct = pct;
                                    int mapped = 2 + (int)(pct * 0.22); // 2% -> 24%
                                    double dlMb = downloaded / 1048576.0;
                                    double totMb = totalBytes / 1048576.0;
                                    ReportRustInstallProgress(
                                        string.Format("1/5: AAE Rust Oyun Motoru indiriliyor ({0:0.0} / {1:0.0} MB - %{2})...", dlMb, totMb, pct),
                                        mapped, AccentCyan
                                    );
                                }
                            }
                        }
                    }

                    ReportRustInstallProgress("1/5: Oyun motoru dosyaları çıkarılıyor...", 25, AccentCyan);
                    string stagingDir = Path.Combine(launcherDataDir, "versions", "_staging_" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(stagingDir);
                    ZipFile.ExtractToDirectory(tempZip, stagingDir);
                    try { File.Delete(tempZip); } catch { }

                    // Handle nested horizon-windows-x64/ folder cleanly
                    string sourceRoot = stagingDir;
                    string nested = Path.Combine(stagingDir, "horizon-windows-x64");
                    if (Directory.Exists(nested) && File.Exists(Path.Combine(nested, "horizon-client.exe"))) {
                        sourceRoot = nested;
                    }

                    // Preserve existing .local resources if upgrading in place
                    string preservedLocal = null;
                    string existingLocal = Path.Combine(verDir, ".local");
                    if (Directory.Exists(existingLocal)) {
                        preservedLocal = Path.Combine(launcherDataDir, "versions", "_local_keep_" + Guid.NewGuid().ToString("N"));
                        Directory.Move(existingLocal, preservedLocal);
                    }
                    if (Directory.Exists(verDir)) {
                        try { Directory.Delete(verDir, true); } catch { }
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(verDir));
                    Directory.Move(sourceRoot, verDir);
                    if (Directory.Exists(stagingDir)) {
                        try { Directory.Delete(stagingDir, true); } catch { }
                    }
                    if (preservedLocal != null && Directory.Exists(preservedLocal)) {
                        try { Directory.Move(preservedLocal, Path.Combine(verDir, ".local")); } catch { }
                    }
                }

                // STEP 2: Dynamically inspect pinned Minecraft version & required Java major from research-lock.json
                string pinnedMcVer = "26.4.1";
                int requiredJavaMajor = 25;
                string lockPath = Path.Combine(verDir, "research-lock.json");
                if (File.Exists(lockPath)) {
                    try {
                        string lockTxt = File.ReadAllText(lockPath, Encoding.UTF8);
                        Match mMc = Regex.Match(lockTxt, "\"minecraft\"\\s*:\\s*\\{[^\\}]*\"version\"\\s*:\\s*\"([^\"]+)\"");
                        if (mMc.Success) pinnedMcVer = mMc.Groups[1].Value;
                        Match mJava = Regex.Match(lockTxt, "\"java_major\"\\s*:\\s*(\\d+)");
                        if (mJava.Success) int.TryParse(mJava.Groups[1].Value, out requiredJavaMajor);
                    } catch { }
                }

                // If resources for this pinned version are already prepared, skip heavy steps!
                string existingRes = ResolveResourcesDir(verDir);
                bool hasExactRes = !string.IsNullOrEmpty(existingRes) &&
                                   existingRes.EndsWith(Path.DirectorySeparatorChar + pinnedMcVer, StringComparison.OrdinalIgnoreCase);

                if (!hasExactRes) {
                    ReportRustInstallProgress("2/5: Java " + requiredJavaMajor + " çalışma zamanı kontrol ediliyor...", 28, AccentCyan);
                    string javaExe = EnsureOfficialJavaBlocking(requiredJavaMajor, m => ReportRustInstallProgress("2/5: " + m, 30, AccentCyan));
                    if (string.IsNullOrEmpty(javaExe) || !File.Exists(javaExe)) {
                        throw new Exception("Java " + requiredJavaMajor + " indirilemedi. İnternet bağlantınızı kontrol edin.");
                    }
                    string javaHome = Path.GetDirectoryName(Path.GetDirectoryName(javaExe));

                    // STEP 3: Download Mojang pinned version json, client jar, server jar, libraries, and assets
                    string mcRoot = Path.Combine(launcherDataDir, "minecraft");
                    string mcVerDir = Path.Combine(mcRoot, "versions", pinnedMcVer);
                    string libRoot = Path.Combine(mcRoot, "libraries");
                    string assetsRoot = Path.Combine(mcRoot, "assets");
                    string nativesDir = Path.Combine(mcVerDir, "natives");
                    Directory.CreateDirectory(mcVerDir);
                    Directory.CreateDirectory(libRoot);
                    Directory.CreateDirectory(nativesDir);
                    Directory.CreateDirectory(Path.Combine(assetsRoot, "indexes"));
                    Directory.CreateDirectory(Path.Combine(assetsRoot, "objects"));

                    string verJsonPath = Path.Combine(mcVerDir, pinnedMcVer + ".json");
                    string clientJarPath = Path.Combine(mcVerDir, pinnedMcVer + ".jar");
                    string serverJarPath = Path.Combine(mcVerDir, "server.jar");
                    string verJson = null;
                    string assetIdxId = null;

                    using (WebClient wc = new WebClient()) {
                        wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                        ReportRustInstallProgress("3/5: Minecraft " + pinnedMcVer + " sürüm bilgileri alınıyor...", 33, AccentCyan);
                        string manifest = wc.DownloadString("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json");
                        Match mVer = Regex.Match(manifest, "\"id\"\\s*:\\s*\"" + Regex.Escape(pinnedMcVer) + "\"[^\\}]*\"url\"\\s*:\\s*\"([^\"]+)\"");
                        if (!mVer.Success) throw new Exception("Minecraft " + pinnedMcVer + " Mojang listesinde bulunamadı.");

                        verJson = wc.DownloadString(mVer.Groups[1].Value);
                        File.WriteAllText(verJsonPath, verJson, Encoding.UTF8);

                        if (!File.Exists(clientJarPath) || new FileInfo(clientJarPath).Length < 1000000) {
                            Match mClient = Regex.Match(verJson, "\"client\"\\s*:\\s*\\{[^\\}]*\"url\"\\s*:\\s*\"([^\"]+\\.jar)\"");
                            if (!mClient.Success) throw new Exception("Client JAR URL bulunamadı.");
                            ReportRustInstallProgress("3/5: Minecraft " + pinnedMcVer + " istemci dosyası indiriliyor...", 36, AccentCyan);
                            wc.DownloadFile(mClient.Groups[1].Value, clientJarPath);
                        }

                        if (!File.Exists(serverJarPath) || new FileInfo(serverJarPath).Length < 1000000) {
                            Match mSrv = Regex.Match(verJson, "\"server\"\\s*:\\s*\\{[^\\}]*\"url\"\\s*:\\s*\"([^\"]+\\.jar)\"");
                            if (!mSrv.Success) throw new Exception("Server JAR URL bulunamadı.");
                            ReportRustInstallProgress("3/5: Minecraft " + pinnedMcVer + " veri paketi indiriliyor...", 40, AccentCyan);
                            wc.DownloadFile(mSrv.Groups[1].Value, serverJarPath);
                        }

                        Match mIdx = Regex.Match(verJson, "\"assetIndex\"\\s*:\\s*\\{[^\\}]*\"id\"\\s*:\\s*\"([^\"]+)\"[^\\}]*\"url\"\\s*:\\s*\"([^\"]+)\"");
                        if (mIdx.Success) {
                            assetIdxId = mIdx.Groups[1].Value;
                            string idxDst = Path.Combine(assetsRoot, "indexes", assetIdxId + ".json");
                            if (!File.Exists(idxDst)) wc.DownloadFile(mIdx.Groups[2].Value, idxDst);
                        }
                    }

                    DownloadLibrariesAndNatives(verJson, libRoot, nativesDir, (msg, pct) => ReportRustInstallProgress("3/5: " + msg, pct, AccentCyan), 42, 54);
                    if (!string.IsNullOrEmpty(assetIdxId)) {
                        DownloadAssetsFromIndex(assetsRoot, assetIdxId, (msg, pct) => ReportRustInstallProgress("3/5: " + msg, pct, AccentCyan), 54, 68);
                    }

                    // STEP 4: Run horizon-prepare.exe silently (ZERO CMD POPUPS!)
                    ReportRustInstallProgress("4/5: Oyun kaynakları Rust motoru için hazırlanıyor (bu işlem ilk seferde 2-4 dk sürer)...", 70, AccentCyan);
                    string prepArgs = string.Format(
                        "--prepare --server-jar \"{0}\" --minecraft-dir \"{1}\" --java-home \"{2}\" --root \"{3}\"",
                        serverJarPath, mcRoot, javaHome, verDir
                    );
                    int prepExit = RunHiddenProcessWithStatus(prepExe, prepArgs, verDir, line => {
                        if (!string.IsNullOrWhiteSpace(line)) {
                            string clean = line.Trim();
                            if (clean.Length > 85) clean = clean.Substring(0, 85) + "...";
                            ReportRustInstallProgress("4/5: Hazırlanıyor — " + clean, 78, AccentCyan);
                        }
                    });
                    if (prepExit != 0) {
                        throw new Exception("Oyun kaynakları hazırlanamadı (Çıkış kodu: " + prepExit + ").");
                    }

                    ReportRustInstallProgress("4/5: Oyun ses dosyaları ekleniyor...", 88, AccentCyan);
                    string soundArgs = string.Format("sounds --minecraft-dir \"{0}\" --root \"{1}\"", mcRoot, verDir);
                    RunHiddenProcessWithStatus(prepExe, soundArgs, verDir, null);
                }

                // STEP 5: Select new engine in settings.json, apply default configs if absent, sync default AAE cape
                ReportRustInstallProgress("5/5: AAE performans ayarları ve pelerin uygulanıyor...", 94, AccentCyan);
                UpdateSelectedRustVersionInSettings(verFolderName);
                EnsureDefaultOptimizedConfigs();
                EnsureDefaultCapeFromCloudQuiet();

                isRustEngineInstalling = false;
                ReportRustInstallProgress("AAE Rust " + pinnedMcVer + " motoru başarıyla kuruldu ve hazır!", 100, AccentGreen);

                Dispatcher.BeginInvoke((Action)(() => {
                    PopulateVersionsList();
                    RefreshInstalledVersionsDropdown();
                    RefreshWardrobePreviews();
                    if (autoLaunchAfter) {
                        LaunchRustEngine(pendingServerAddress, pendingNetBoost);
                    }
                }));
            } catch (Exception ex) {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                isRustEngineInstalling = false;
                ReportRustInstallProgress("Motor kurulum hatası: " + ex.Message, 0, AccentRed);
            }
        });
    }

    private int RunHiddenProcessWithStatus(string exePath, string args, string workDir, Action<string> onLine) {
        ProcessStartInfo psi = new ProcessStartInfo {
            FileName = exePath,
            Arguments = args,
            WorkingDirectory = workDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (Process p = Process.Start(psi)) {
            if (p == null) return -1;
            p.OutputDataReceived += (s, e) => { if (onLine != null && e.Data != null) onLine(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (onLine != null && e.Data != null) onLine(e.Data); };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            p.WaitForExit();
            return p.ExitCode;
        }
    }

    private void UpdateSelectedRustVersionInSettings(string versionFolder) {
        try {
            Directory.CreateDirectory(launcherDataDir);
            if (File.Exists(settingsPath)) {
                string txt = File.ReadAllText(settingsPath, Encoding.UTF8);
                if (Regex.IsMatch(txt, "\"selected\"\\s*:\\s*\"[^\"]*\"")) {
                    txt = Regex.Replace(txt, "\"selected\"\\s*:\\s*\"[^\"]*\"", "\"selected\": \"" + versionFolder + "\"");
                } else {
                    txt = Regex.Replace(txt, "\"selected\"\\s*:\\s*null", "\"selected\": \"" + versionFolder + "\"");
                }
                File.WriteAllText(settingsPath, txt, Encoding.UTF8);
            } else {
                string fresh = "{\n  \"selected\": \"" + versionFolder + "\",\n  \"appearance\": \"dark\",\n  \"performance\": true\n}\n";
                File.WriteAllText(settingsPath, fresh, Encoding.UTF8);
            }
        } catch { }
    }

    private void EnsureDefaultOptimizedConfigs() {
        try {
            Directory.CreateDirectory(gameDir);
            string gfxPath = Path.Combine(gameDir, "horizon-graphics.txt");
            if (!File.Exists(gfxPath)) {
                WriteKvUpdates(gfxPath, new Dictionary<string, string> {
                    { "preset", "custom" },
                    { "presentMode", "immediate" },
                    { "workers", "3" },
                    { "gpuCulling", "true" },
                    { "shadowCache", "true" },
                    { "caveCulling", "true" },
                    { "entityCulling", "true" },
                    { "particleCulling", "true" },
                    { "leafCulling", "true" },
                    { "chunkUpdates", "2" },
                    { "uploadBudgetKiB", "4096" },
                    { "textureBudgetMiB", "128" },
                    { "framePacing", "efficient" }
                });
            }
            string extPath = Path.Combine(gameDir, "horizon-extras.txt");
            if (!File.Exists(extPath)) {
                WriteKvUpdates(extPath, new Dictionary<string, string> {
                    { "pregen", "true" },
                    { "fullbright", "true" },
                    { "zoom", "true" },
                    { "zoomKey", "key.keyboard.c" },
                    { "hudFps", "true" },
                    { "hudPing", "true" },
                    { "hudKeys", "true" },
                    { "hudCps", "true" },
                    { "hudArmour", "true" },
                    { "lowFire", "25" },
                    { "clearWater", "true" },
                    { "mouseTweaks", "true" },
                    { "threeDSkinLayers", "false" },
                    { "discordPresence", "false" },
                    { "horizonMarks", "false" }
                });
            }
            string optPath = Path.Combine(gameDir, "options.txt");
            if (!File.Exists(optPath)) {
                WriteKvUpdates(optPath, new Dictionary<string, string> {
                    { "renderDistance", "8" },
                    { "simulationDistance", "6" },
                    { "enableVsync", "false" },
                    { "syncChunkWrites", "false" },
                    { "pauseOnLostFocus", "false" },
                    { "maxFps", "260" }
                });
            }
        } catch { }
    }

    // =========================================================================
    // LIVE CLOUDFLARE COSMETICS NETWORK (Upload / Sync Skin & AAE Cape)
    // =========================================================================
    private string GetActiveCosmeticsWorkerBase() {
        string u = string.IsNullOrWhiteSpace(cosmeticsWorkerUrl) ? DefaultCosmeticsWorkerUrl : cosmeticsWorkerUrl.Trim();
        return u.TrimEnd('/');
    }

    private void EnsureDefaultCapeFromCloudQuiet() {
        try {
            string capePath = Path.Combine(gameDir, @"capes\AAE_Cape.png");
            if (File.Exists(capePath) && new FileInfo(capePath).Length > 100) return;
            Directory.CreateDirectory(Path.GetDirectoryName(capePath));
            using (WebClient wc = new WebClient()) {
                wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                try {
                    wc.DownloadFile(GetActiveCosmeticsWorkerBase() + "/assets/cape/default.png", capePath);
                    return;
                } catch { }
                try {
                    wc.DownloadFile("https://raw.githubusercontent.com/" + githubRepo + "/main/cosmetics/capes/AAE_Cape.png", capePath);
                } catch { }
            }
        } catch { }
    }

    private void UploadPlayerCosmeticsToCloudAsync() {
        string user = selectedAccount;
        if (string.IsNullOrWhiteSpace(user)) return;
        string baseUrl = GetActiveCosmeticsWorkerBase();
        if (lblWardrobeStatus != null) {
            lblWardrobeStatus.Foreground = AccentCyan;
            lblWardrobeStatus.Text = user + " skin ve pelerini AAE Bulut Ağına yükleniyor...";
        }

        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                int uploaded = 0;
                string skinPath = Path.Combine(gameDir, @"skins\PROAAE.png");
                string capePath = Path.Combine(gameDir, @"capes\AAE_Cape.png");

                if (File.Exists(skinPath)) {
                    byte[] bytes = File.ReadAllBytes(skinPath);
                    using (WebClient wc = new WebClient()) {
                        wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                        wc.Headers.Add("Content-Type", "image/png");
                        wc.Headers.Add("X-Skin-Model", skinModel);
                        wc.UploadData(baseUrl + "/player/" + Uri.EscapeDataString(user) + "/skin", "POST", bytes);
                        uploaded++;
                    }
                }
                if (File.Exists(capePath)) {
                    byte[] bytes = File.ReadAllBytes(capePath);
                    using (WebClient wc = new WebClient()) {
                        wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                        wc.Headers.Add("Content-Type", "image/png");
                        wc.UploadData(baseUrl + "/player/" + Uri.EscapeDataString(user) + "/cape", "POST", bytes);
                        uploaded++;
                    }
                }

                if (uploaded == 0) throw new Exception("Yüklenecek skin veya pelerin dosyası bulunamadı.");
                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblWardrobeStatus != null) {
                        lblWardrobeStatus.Foreground = AccentGreen;
                        lblWardrobeStatus.Text = string.Format("{0} için {1} kozmetik AAE Cloudflare ağına yüklendi! Diğer AAE oyuncuları artık görebilir.", user, uploaded);
                    }
                    UpdateStatus("AAE Bulut Kozmetikleri güncellendi (" + user + ").");
                }));
            } catch (Exception ex) {
                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblWardrobeStatus != null) {
                        lblWardrobeStatus.Foreground = AccentAmber;
                        lblWardrobeStatus.Text = "AAE Bulut yükleme hatası: " + ex.Message;
                    }
                }));
            }
        });
    }

    private void SyncPlayerCosmeticsFromCloudAsync() {
        string user = selectedAccount;
        string baseUrl = GetActiveCosmeticsWorkerBase();
        if (lblWardrobeStatus != null) {
            lblWardrobeStatus.Foreground = AccentCyan;
            lblWardrobeStatus.Text = "AAE Bulut Ağından kozmetikler eşitleniyor...";
        }

        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                int synced = 0;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                    string profJson = wc.DownloadString(baseUrl + "/player/" + Uri.EscapeDataString(user));
                    Match mSkin = Regex.Match(profJson, "\"skinUrl\"\\s*:\\s*\"(https://[^\"]+)\"");
                    if (mSkin.Success) {
                        string skinDst = Path.Combine(gameDir, @"skins\PROAAE.png");
                        Directory.CreateDirectory(Path.GetDirectoryName(skinDst));
                        wc.DownloadFile(mSkin.Groups[1].Value, skinDst);
                        synced++;
                    }
                    Match mCape = Regex.Match(profJson, "\"capeUrl\"\\s*:\\s*\"(https://[^\"]+)\"");
                    if (mCape.Success) {
                        string capeDst = Path.Combine(gameDir, @"capes\AAE_Cape.png");
                        Directory.CreateDirectory(Path.GetDirectoryName(capeDst));
                        wc.DownloadFile(mCape.Groups[1].Value, capeDst);
                        synced++;
                    }
                    Match mModel = Regex.Match(profJson, "\"model\"\\s*:\\s*\"(slim|classic)\"");
                    string cloudModel = mModel.Success ? mModel.Groups[1].Value : null;

                    Dispatcher.BeginInvoke((Action)(() => {
                        if (!string.IsNullOrEmpty(cloudModel)) SetSkinModel(cloudModel);
                        RefreshWardrobePreviews();
                        if (lblWardrobeStatus != null) {
                            lblWardrobeStatus.Foreground = AccentGreen;
                            lblWardrobeStatus.Text = "AAE Bulut Ağından " + synced + " kozmetik başarıyla indirildi ve aktif edildi!";
                        }
                        UpdateStatus("AAE Bulut kozmetikleri eşitlendi.");
                    }));
                }
            } catch (Exception ex) {
                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblWardrobeStatus != null) {
                        lblWardrobeStatus.Foreground = AccentAmber;
                        lblWardrobeStatus.Text = "AAE Bulut eşitleme hatası: " + ex.Message;
                    }
                }));
            }
        });
    }
}
