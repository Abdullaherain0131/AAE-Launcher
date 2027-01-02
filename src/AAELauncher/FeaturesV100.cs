using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class AAELauncherWindow : Window {
    // =========================================================================
    // v10.1.0 â€” GITHUB-OPTIMIZED ZERO-JAVA RUST 26.4.1 ENGINE INSTALLER + CLOUDFLARE COSMETICS
    // =========================================================================
    private const string DefaultCosmeticsWorkerUrl = "https://aae-cosmetics.abdullahasimersin.workers.dev";
    private const string EngineReleaseTag = "engine-26.4.1";
    private const string FallbackEngineId = "aae-rust-26.4.1";
    private const string FallbackMcVersion = "26.4.1";
    private const string FallbackEngineZipUrl = "https://github.com/Abdullaherain0131/AAE-Launcher/releases/download/engine-26.4.1/AAE-Engine-26.4.1-win-x64.zip";
    private const string FallbackEngineZipSha256 = "E29B2BDA5F80E8BFE90F7E3A70C8B255A78A7F4AD994FFC055493FD0F91610F4";
    private const string FallbackFactsUrl = "https://github.com/Abdullaherain0131/AAE-Launcher/releases/download/engine-26.4.1/aae-facts-26.4.1.hfacts";
    private const string FallbackFactsSha256 = "9086A7A3BBF1572DE53A44F31562C24DCC02308250FE413DE79724E978EF5B83";
    private const string FallbackClientJarUrl = "https://piston-data.mojang.com/v1/objects/c51ee711a01fe08367403248f57ab6be85b372ac/client.jar";
    private const string FallbackClientJarSha1 = "c51ee711a01fe08367403248f57ab6be85b372ac";
    private const string FallbackAssetIndexId = "36";
    private const string FallbackAssetIndexUrl = "https://piston-meta.mojang.com/v1/packages/0ce67b61b37acccf33b9851b92095c2b8343f9a9/36.json";

    private string cosmeticsWorkerUrl = DefaultCosmeticsWorkerUrl;
    private volatile bool isRustEngineInstalling = false;
    private volatile bool isRustSoundsInstalling = false;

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
            Text = "AAE Rust 26.4.1 Oyun Motoru hazÄ±rlanÄ±yor...",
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

    private static string ComputeFileSha1(string filePath) {
        using (SHA1 sha = SHA1.Create())
        using (FileStream fs = File.OpenRead(filePath)) {
            byte[] hash = sha.ComputeHash(fs);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    private void StreamDownloadWithRetry(string url, string dstPath, string label, int pctStart, int pctEnd, string expectedSha256, string expectedSha1) {
        Directory.CreateDirectory(Path.GetDirectoryName(dstPath));

        // Reuse already-verified file on disk if hash matches!
        if (File.Exists(dstPath) && new FileInfo(dstPath).Length > 0) {
            if (!string.IsNullOrEmpty(expectedSha256) &&
                string.Equals(ComputeFileSha256(dstPath), expectedSha256, StringComparison.OrdinalIgnoreCase)) {
                ReportRustInstallProgress(label + " (Ã¶nbellekten doÄŸrulandÄ±)", pctEnd, AccentCyan);
                return;
            }
            if (!string.IsNullOrEmpty(expectedSha1) &&
                string.Equals(ComputeFileSha1(dstPath), expectedSha1, StringComparison.OrdinalIgnoreCase)) {
                ReportRustInstallProgress(label + " (Ã¶nbellekten doÄŸrulandÄ±)", pctEnd, AccentCyan);
                return;
            }
        }

        string partPath = dstPath + ".part";
        Exception lastEx = null;
        for (int attempt = 1; attempt <= 3; attempt++) {
            try {
                if (File.Exists(partPath)) { try { File.Delete(partPath); } catch { } }
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "AAE-Launcher/" + CurrentLauncherVersion;
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 30000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream src = resp.GetResponseStream())
                using (FileStream dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    long totalBytes = resp.ContentLength;
                    byte[] buf = new byte[65536];
                    long downloaded = 0;
                    int lastReportedPct = -1;
                    int read;
                    while ((read = src.Read(buf, 0, buf.Length)) > 0) {
                        dst.Write(buf, 0, read);
                        downloaded += read;
                        if (totalBytes > 0) {
                            int rawPct = (int)((downloaded * 100L) / totalBytes);
                            if (rawPct != lastReportedPct && (rawPct % 2 == 0 || rawPct == 100)) {
                                lastReportedPct = rawPct;
                                int mapped = pctStart + (int)((pctEnd - pctStart) * (rawPct / 100.0));
                                ReportRustInstallProgress(
                                    string.Format("{0} ({1:0.0} / {2:0.0} MB - %{3})", label, downloaded / 1048576.0, totalBytes / 1048576.0, rawPct),
                                    mapped, AccentCyan
                                );
                            }
                        }
                    }
                }

                if (!string.IsNullOrEmpty(expectedSha256)) {
                    string actual = ComputeFileSha256(partPath);
                    if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase)) {
                        throw new Exception("SHA-256 doÄŸrulamasÄ± uyuÅŸmadÄ± (dosya bozuk inmiÅŸ olabilir).");
                    }
                }
                if (!string.IsNullOrEmpty(expectedSha1)) {
                    string actual = ComputeFileSha1(partPath);
                    if (!string.Equals(actual, expectedSha1, StringComparison.OrdinalIgnoreCase)) {
                        throw new Exception("SHA-1 doÄŸrulamasÄ± uyuÅŸmadÄ± (dosya eksik inmiÅŸ olabilir).");
                    }
                }

                if (File.Exists(dstPath)) { try { File.Delete(dstPath); } catch { } }
                File.Move(partPath, dstPath);
                return;
            } catch (Exception ex) {
                lastEx = ex;
                try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                if (attempt < 3) {
                    ReportRustInstallProgress(label + " â€” yeniden deneniyor (" + (attempt + 1) + "/3)...", pctStart, AccentAmber);
                    Thread.Sleep(1500);
                }
            }
        }
        throw new Exception(label + " indirilemedi: " + (lastEx != null ? lastEx.Message : "Bilinmeyen aÄŸ hatasÄ±"));
    }

    private static void ExtractZipSafeFlat(string zipPath, string destDir) {
        Directory.CreateDirectory(destDir);
        using (ZipArchive za = ZipFile.OpenRead(zipPath)) {
            foreach (ZipArchiveEntry entry in za.Entries) {
                if (string.IsNullOrEmpty(entry.Name)) continue;
                string rel = entry.FullName.Replace('/', '\\').TrimStart('\\');
                if (rel.StartsWith("horizon-windows-x64\\", StringComparison.OrdinalIgnoreCase)) {
                    rel = rel.Substring("horizon-windows-x64\\".Length);
                }
                if (string.IsNullOrEmpty(rel)) continue;
                string dst = Path.Combine(destDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                entry.ExtractToFile(dst, true);
            }
        }
    }

    private void DownloadAssetObjectsFiltered(string assetsRoot, string assetIndexId, bool soundsOnly, Action<string, int> progressCb, int pctStart, int pctEnd) {
        string idxPath = Path.Combine(assetsRoot, "indexes", assetIndexId + ".json");
        if (!File.Exists(idxPath)) return;
        string idxJson = File.ReadAllText(idxPath, Encoding.UTF8);

        var missing = new List<Tuple<string, long>>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Match each object entry: "key": { "hash": "...", "size": 1234 }
        foreach (Match m in Regex.Matches(idxJson, "\"([^\"]+)\"\\s*:\\s*\\{\\s*\"hash\"\\s*:\\s*\"([a-fA-F0-9]{40})\"\\s*,\\s*\"size\"\\s*:\\s*(\\d+)")) {
            string assetKey = m.Groups[1].Value;
            bool isSound = assetKey.StartsWith("minecraft/sounds/", StringComparison.OrdinalIgnoreCase);
            if (soundsOnly && !isSound) continue;
            if (!soundsOnly && isSound) continue;

            string h = m.Groups[2].Value.ToLowerInvariant();
            long expectedSize = 0;
            long.TryParse(m.Groups[3].Value, out expectedSize);
            if (!seen.Add(h)) continue;

            string objPath = Path.Combine(assetsRoot, "objects", h.Substring(0, 2), h);
            if (!File.Exists(objPath) || (expectedSize > 0 && new FileInfo(objPath).Length != expectedSize)) {
                missing.Add(Tuple.Create(h, expectedSize));
            }
        }

        if (missing.Count == 0) return;

        ServicePointManager.DefaultConnectionLimit = 16;
        string objectsRoot = Path.Combine(assetsRoot, "objects");
        Directory.CreateDirectory(objectsRoot);

        int total = missing.Count;
        int done = 0;
        int parallelism = soundsOnly ? 6 : 12;
        Parallel.ForEach(missing, new ParallelOptions { MaxDegreeOfParallelism = parallelism }, item => {
            string hash = item.Item1;
            long expectedSize = item.Item2;
            string sub = hash.Substring(0, 2);
            string dir = Path.Combine(objectsRoot, sub);
            string dst = Path.Combine(dir, hash);
            Directory.CreateDirectory(dir);
            string url = "https://resources.download.minecraft.net/" + sub + "/" + hash;

            for (int attempt = 1; attempt <= 3; attempt++) {
                try {
                    string tmp = dst + ".tmp";
                    using (WebClient wc = new WebClient()) {
                        wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                        wc.DownloadFile(url, tmp);
                    }
                    if (expectedSize <= 0 || new FileInfo(tmp).Length == expectedSize) {
                        if (File.Exists(dst)) { try { File.Delete(dst); } catch { } }
                        File.Move(tmp, dst);
                        break;
                    }
                    try { File.Delete(tmp); } catch { }
                } catch {
                    if (attempt < 3) Thread.Sleep(400);
                }
            }

            int cur = Interlocked.Increment(ref done);
            if (progressCb != null && (cur % (soundsOnly ? 80 : 10) == 0 || cur == total)) {
                int pct = pctStart + (int)((pctEnd - pctStart) * (double)cur / total);
                progressCb(
                    string.Format(soundsOnly ? "Oyun sesleri arka planda indiriliyor ({0}/{1})..." : "Temel dil/doku varlÄ±klarÄ± indiriliyor ({0}/{1})...", cur, total),
                    pct
                );
            }
        });
    }

    /// <summary>
    /// Ultra-fast GitHub-optimized, ZERO-JAVA Rust 26.4.1 engine installer!
    /// Uses pre-patched AAE-Engine-26.4.1-win-x64.zip + 4.25 MB aae-facts-26.4.1.hfacts from GitHub Releases
    /// and `horizon-prepare.exe assemble` so any Windows PC installs and plays without Java 25 or 5-minute builds.
    /// </summary>
    private void EnsureAndInstallRustEngineAsync(bool forceUpgrade, bool autoLaunchAfter, string pendingServerAddress, bool pendingNetBoost) {
        if (isRustEngineInstalling) {
            UpdateStatus("AAE Rust 26.4.1 motoru zaten indiriliyor, lÃ¼tfen bitmesini bekleyin...");
            return;
        }
        isRustEngineInstalling = true;

        Task.Run(() => {
            string logPath = Path.Combine(Path.GetTempPath(), "aae_rust_install.log");
            StringBuilder installLog = new StringBuilder();
            installLog.AppendLine("=== AAE Launcher v" + CurrentLauncherVersion + " Rust Engine Setup (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ") ===");
            try {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                ServicePointManager.DefaultConnectionLimit = 16;

                // 0. Fetch live engine-manifest.json from GitHub Release (with built-in verified fallback!)
                string engineId = FallbackEngineId;
                string mcVer = FallbackMcVersion;
                string engineZipUrl = FallbackEngineZipUrl;
                string engineZipSha256 = FallbackEngineZipSha256;
                string factsUrl = FallbackFactsUrl;
                string factsSha256 = FallbackFactsSha256;
                string clientJarUrl = FallbackClientJarUrl;
                string clientJarSha1 = FallbackClientJarSha1;
                string assetIdxId = FallbackAssetIndexId;
                string assetIdxUrl = FallbackAssetIndexUrl;

                ReportRustInstallProgress("1/4: GitHub'dan en gÃ¼ncel AAE Rust motor bilgisi alÄ±nÄ±yor...", 2, AccentCyan);
                try {
                    string repo = string.IsNullOrWhiteSpace(githubRepo) ? "Abdullaherain0131/AAE-Launcher" : githubRepo.Trim();
                    string manifestUrl = "https://github.com/" + repo + "/releases/download/" + EngineReleaseTag + "/engine-manifest.json";
                    using (WebClient wc = new WebClient()) {
                        wc.Encoding = Encoding.UTF8;
                        wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                        string mj = wc.DownloadString(manifestUrl);
                        Match m;
                        if ((m = Regex.Match(mj, "\"engineId\"\\s*:\\s*\"([^\"]+)\"")).Success) engineId = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"minecraftVersion\"\\s*:\\s*\"([^\"]+)\"")).Success) mcVer = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"engineZipUrl\"\\s*:\\s*\"([^\"]+)\"")).Success) engineZipUrl = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"engineZipSha256\"\\s*:\\s*\"([^\"]+)\"")).Success) engineZipSha256 = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"factsUrl\"\\s*:\\s*\"([^\"]+)\"")).Success) factsUrl = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"factsSha256\"\\s*:\\s*\"([^\"]+)\"")).Success) factsSha256 = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"clientJarUrl\"\\s*:\\s*\"([^\"]+)\"")).Success) clientJarUrl = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"clientJarSha1\"\\s*:\\s*\"([^\"]+)\"")).Success) clientJarSha1 = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"assetIndexId\"\\s*:\\s*\"([^\"]+)\"")).Success) assetIdxId = m.Groups[1].Value;
                        if ((m = Regex.Match(mj, "\"assetIndexUrl\"\\s*:\\s*\"([^\"]+)\"")).Success) assetIdxUrl = m.Groups[1].Value;
                        installLog.AppendLine("Loaded engine-manifest.json from GitHub: " + engineId + " (MC " + mcVer + ")");
                    }
                } catch (Exception mfEx) {
                    installLog.AppendLine("Manifest fetch fallback used: " + mfEx.Message);
                }

                string verDir = Path.Combine(launcherDataDir, "versions", engineId);
                string exePath = ResolveClientExeInVersionDir(verDir);
                string prepExe = Path.Combine(verDir, "horizon-prepare.exe");
                string cacheDir = Path.Combine(launcherDataDir, "cache");
                Directory.CreateDirectory(cacheDir);

                // STEP 1: Download & extract stripped, GUI-patched & AAE-rebranded AAE-Engine-26.4.1-win-x64.zip
                if (forceUpgrade || string.IsNullOrEmpty(exePath) || !File.Exists(prepExe)) {
                    // Close any locked running AAE-Client or horizon-client before overwriting binaries
                    try {
                        foreach (string pname in new[] { "AAE-Client", "horizon-client" }) {
                            foreach (Process hp in Process.GetProcessesByName(pname)) {
                                try { hp.Kill(); hp.WaitForExit(1500); } catch { }
                            }
                        }
                    } catch { }

                    string zipCache = Path.Combine(cacheDir, "AAE-Engine-" + mcVer + "-win-x64.zip");
                    StreamDownloadWithRetry(engineZipUrl, zipCache, "1/4: AAE Rust " + mcVer + " Motoru indiriliyor", 4, 34, engineZipSha256, null);

                    ReportRustInstallProgress("1/4: Oyun motoru dosyalarÄ± kuruluyor...", 36, AccentCyan);
                    ExtractZipSafeFlat(zipCache, verDir);
                    installLog.AppendLine("Extracted engine zip cleanly to " + verDir);
                }

                // Check if resources are already assembled for this version
                string assembledOut = Path.Combine(verDir, ".local", "horizon-client", mcVer);
                bool resourcesReady = File.Exists(Path.Combine(assembledOut, "horizon-resources.json")) &&
                                      File.Exists(Path.Combine(assembledOut, "facts.json")) &&
                                      Directory.Exists(Path.Combine(assembledOut, "assets"));

                if (!resourcesReady) {
                    // STEP 2: Download tiny 4.25 MB pre-computed facts archive from GitHub (eliminates Java 25 & 5-min data generator!)
                    string factsCache = Path.Combine(cacheDir, "aae-facts-" + mcVer + ".hfacts");
                    StreamDownloadWithRetry(factsUrl, factsCache, "2/4: HÄ±zlÄ± kurulum tablolarÄ± indiriliyor (4.25 MB)", 38, 45, factsSha256, null);

                    // STEP 3: Download Mojang client.jar + asset index + ONLY 173 non-sound assets (~96 MB instead of 463 MB!)
                    string mcRoot = Path.Combine(launcherDataDir, "minecraft");
                    string mcVerDir = Path.Combine(mcRoot, "versions", mcVer);
                    string assetsRoot = Path.Combine(mcRoot, "assets");
                    string indexesDir = Path.Combine(assetsRoot, "indexes");
                    Directory.CreateDirectory(mcVerDir);
                    Directory.CreateDirectory(indexesDir);
                    Directory.CreateDirectory(Path.Combine(assetsRoot, "objects"));

                    string clientJarPath = Path.Combine(mcVerDir, mcVer + ".jar");
                    StreamDownloadWithRetry(clientJarUrl, clientJarPath, "3/4: Minecraft " + mcVer + " istemcisi indiriliyor", 46, 58, null, clientJarSha1);

                    string assetIdxPath = Path.Combine(indexesDir, assetIdxId + ".json");
                    if (!File.Exists(assetIdxPath) || new FileInfo(assetIdxPath).Length < 1000) {
                        StreamDownloadWithRetry(assetIdxUrl, assetIdxPath, "3/4: VarlÄ±k indeksi indiriliyor", 58, 60, null, null);
                    }

                    ReportRustInstallProgress("3/4: Dil, yazÄ± tipi ve menÃ¼ varlÄ±klarÄ± indiriliyor...", 61, AccentCyan);
                    DownloadAssetObjectsFiltered(assetsRoot, assetIdxId, false, (msg, pct) => ReportRustInstallProgress("3/4: " + msg, pct, AccentCyan), 61, 76);

                    // STEP 4: Java-FREE assembly (`horizon-prepare.exe assemble`) â€” zero Java, zero CMD popup!
                    ReportRustInstallProgress("4/4: Oyun kaynaklarÄ± Java olmadan birleÅŸtiriliyor...", 78, AccentCyan);
                    Directory.CreateDirectory(Path.GetDirectoryName(assembledOut));
                    string assembleArgs = string.Format(
                        "assemble --facts \"{0}\" --client-jar \"{1}\" --asset-index \"{2}\" --assets-dir \"{3}\" --output \"{4}\"",
                        factsCache, clientJarPath, assetIdxPath, assetsRoot, assembledOut
                    );
                    installLog.AppendLine("Running: " + prepExe + " " + assembleArgs);

                    string lastOutputLine = "";
                    int stepPct = 78;
                    int asmExit = RunHiddenProcessWithStatus(prepExe, assembleArgs, verDir, line => {
                        if (!string.IsNullOrWhiteSpace(line)) {
                            string clean = line.Trim();
                            installLog.AppendLine("  [assemble] " + clean);
                            lastOutputLine = clean;
                            if (clean.IndexOf("world generator", StringComparison.OrdinalIgnoreCase) >= 0) stepPct = 85;
                            else if (clean.IndexOf("Panorama", StringComparison.OrdinalIgnoreCase) >= 0) stepPct = 88;
                            else if (clean.IndexOf("Language", StringComparison.OrdinalIgnoreCase) >= 0) stepPct = 92;
                            else if (clean.IndexOf("Assembled", StringComparison.OrdinalIgnoreCase) >= 0) stepPct = 95;
                            string shortLine = clean.Length > 76 ? clean.Substring(0, 76) + "..." : clean;
                            ReportRustInstallProgress("4/4: " + shortLine, stepPct, AccentCyan);
                        }
                    });
                    installLog.AppendLine("assemble exit code: " + asmExit);
                    if (asmExit != 0) {
                        throw new Exception("Kaynak birleÅŸtirme baÅŸarÄ±sÄ±z (kod " + asmExit + "): " + lastOutputLine);
                    }
                }

                // STEP 5: Finalize settings.json, optimized configs, AAE Cape & AAE InventoryMove mod
                ReportRustInstallProgress("4/4: AAE performans ayarlarÄ±, InventoryMove modu ve pelerin uygulanÄ±yor...", 96, AccentCyan);
                UpdateSelectedRustVersionInSettings(engineId);
                EnsureDefaultOptimizedConfigs();
                EnsureDefaultCapeFromCloudQuiet();
                EnsureAaeInventoryMoveModQuiet();

                File.WriteAllText(logPath, installLog.ToString(), Encoding.UTF8);
                isRustEngineInstalling = false;
                ReportRustInstallProgress("AAE Rust " + mcVer + " hazÄ±r! Oyun baÅŸlatÄ±lÄ±yor...", 100, AccentGreen);

                // Kick off silent background sound installer if sounds aren't installed yet
                EnsureRustSoundsInBackgroundAsync(verDir, mcVer, assetIdxId);

                Dispatcher.BeginInvoke((Action)(() => {
                    PopulateVersionsList();
                    RefreshInstalledVersionsDropdown();
                    RefreshWardrobePreviews();
                    if (autoLaunchAfter) {
                        LaunchRustEngine(pendingServerAddress, pendingNetBoost);
                    }
                }));
            } catch (Exception ex) {
                installLog.AppendLine("ERROR: " + ex.ToString());
                try { File.WriteAllText(logPath, installLog.ToString(), Encoding.UTF8); } catch { }
                isRustEngineInstalling = false;
                ReportRustInstallProgress("Kurulum hatasÄ±: " + ex.Message, 0, AccentRed);
                Dispatcher.BeginInvoke((Action)(() => {
                    MessageBox.Show(
                        "AAE Rust motoru kurulumunda hata oluÅŸtu:\n\n" + ex.Message +
                        "\n\nDetaylÄ± gÃ¼nlÃ¼k: " + logPath +
                        "\n\nTekrar denemek iÃ§in OYNA dÃ¼ÄŸmesine basabilirsiniz (inen dosyalar korunur).",
                        "AAE Launcher â€” Motor Kurulumu", MessageBoxButton.OK, MessageBoxImage.Warning
                    );
                }));
            }
        });
    }

    private void EnsureRustSoundsInBackgroundAsync(string verDir, string mcVer, string assetIdxId) {
        if (isRustSoundsInstalling) return;
        string soundsDir = Path.Combine(verDir, ".local", "horizon-client", mcVer, "assets", "minecraft", "sounds");
        if (Directory.Exists(soundsDir)) {
            try {
                if (Directory.GetFiles(soundsDir, "*", SearchOption.AllDirectories).Length > 1000) return;
            } catch { }
        }
        isRustSoundsInstalling = true;
        Task.Run(() => {
            try {
                string mcRoot = Path.Combine(launcherDataDir, "minecraft");
                string assetsRoot = Path.Combine(mcRoot, "assets");
                string prepExe = Path.Combine(verDir, "horizon-prepare.exe");
                if (!File.Exists(prepExe)) return;

                DownloadAssetObjectsFiltered(assetsRoot, assetIdxId, true, (msg, pct) => {
                    Dispatcher.BeginInvoke((Action)(() => UpdateStatus(msg)));
                }, 0, 95);

                string soundArgs = string.Format("sounds --minecraft-dir \"{0}\" --root \"{1}\"", mcRoot, verDir);
                int ec = RunHiddenProcessWithStatus(prepExe, soundArgs, verDir, null);
                if (ec == 0) {
                    Dispatcher.BeginInvoke((Action)(() => UpdateStatus("Oyun sesleri arka planda eksiksiz kuruldu (sonraki aÃ§Ä±lÄ±ÅŸta aktif).")));
                }
            } catch { }
            finally {
                isRustSoundsInstalling = false;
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
                    { "gpuCulling", "on" },
                    { "shadowCache", "true" },
                    { "caveCulling", "true" },
                    { "entityCulling", "async" },
                    { "particleCulling", "async" },
                    { "leafCulling", "on" },
                    { "chunkUpdates", "2" },
                    { "uploadBudgetKiB", "4096" },
                    { "textureBudgetMiB", "128" },
                    { "lodDiskCacheMiB", "0" },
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
                    { "horizonMarks", "false" },
                    { "horizonListed", "false" }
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

    private void EnsureAaeInventoryMoveModQuiet() {
        try {
            string modsDir = Path.Combine(gameDir, "mods");
            Directory.CreateDirectory(modsDir);
            string dst = Path.Combine(modsDir, "aae_inventorymove.hmod");
            if (File.Exists(dst) && new FileInfo(dst).Length > 10000) return;
            if (File.Exists(dst + ".disabled")) return; // Respect user choice if explicitly disabled
            string repo = string.IsNullOrWhiteSpace(githubRepo) ? "Abdullaherain0131/AAE-Launcher" : githubRepo.Trim();
            string url = "https://github.com/" + repo + "/releases/download/" + EngineReleaseTag + "/aae_inventorymove.hmod";
            using (WebClient wc = new WebClient()) {
                wc.Headers.Add("User-Agent", "AAE-Launcher/" + CurrentLauncherVersion);
                string tmp = dst + ".tmp";
                wc.DownloadFile(url, tmp);
                if (new FileInfo(tmp).Length > 10000) {
                    if (File.Exists(dst)) { try { File.Delete(dst); } catch { } }
                    File.Move(tmp, dst);
                } else {
                    try { File.Delete(tmp); } catch { }
                }
            }
        } catch { }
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
            lblWardrobeStatus.Text = user + " skin ve pelerini AAE Bulut AÄŸÄ±na yÃ¼kleniyor...";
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

                if (uploaded == 0) throw new Exception("YÃ¼klenecek skin veya pelerin dosyasÄ± bulunamadÄ±.");
                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblWardrobeStatus != null) {
                        lblWardrobeStatus.Foreground = AccentGreen;
                        lblWardrobeStatus.Text = string.Format("{0} iÃ§in {1} kozmetik AAE Cloudflare aÄŸÄ±na yÃ¼klendi! DiÄŸer AAE oyuncularÄ± artÄ±k gÃ¶rebilir.", user, uploaded);
                    }
                    UpdateStatus("AAE Bulut Kozmetikleri gÃ¼ncellendi (" + user + ").");
                }));
            } catch (Exception ex) {
                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblWardrobeStatus != null) {
                        lblWardrobeStatus.Foreground = AccentAmber;
                        lblWardrobeStatus.Text = "AAE Bulut yÃ¼kleme hatasÄ±: " + ex.Message;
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
            lblWardrobeStatus.Text = "AAE Bulut AÄŸÄ±ndan kozmetikler eÅŸitleniyor...";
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
                            lblWardrobeStatus.Text = "AAE Bulut AÄŸÄ±ndan " + synced + " kozmetik baÅŸarÄ±yla indirildi ve aktif edildi!";
                        }
                        UpdateStatus("AAE Bulut kozmetikleri eÅŸitlendi.");
                    }));
                }
            } catch (Exception ex) {
                Dispatcher.BeginInvoke((Action)(() => {
                    if (lblWardrobeStatus != null) {
                        lblWardrobeStatus.Foreground = AccentAmber;
                        lblWardrobeStatus.Text = "AAE Bulut eÅŸitleme hatasÄ±: " + ex.Message;
                    }
                }));
            }
        });
    }
}
