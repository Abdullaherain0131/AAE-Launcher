using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

public partial class AAELauncherWindow : Window {
    private ComboBox cmbViaProxyVer;
    private Process activeViaProxyProc = null;

    private void StopActiveViaProxy() {
        try {
            if (activeViaProxyProc != null && !activeViaProxyProc.HasExited) {
                activeViaProxyProc.Kill();
            }
        } catch { }
        activeViaProxyProc = null;
    }

    private string GetSelectedViaProxyVersion() {
        if (cmbViaProxyVer == null || cmbViaProxyVer.SelectedItem == null) return "Doğrudan (Rust 26.3)";
        return cmbViaProxyVer.SelectedItem.ToString();
    }

    private static int GetFreeTcpPort() {
        TcpListener l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    /// <summary>
    /// Starts ViaProxy headless protocol translator so Rust 26.3 client can connect to legacy
    /// Minecraft servers (1.8.9 - 1.21.4). Returns "127.0.0.1:<localPort>" on success, or null on error.
    /// </summary>
    private string EnsureAndStartViaProxy(string host, int port, string targetVer) {
        try {
            string javaExe = EnsureOfficialJavaBlocking(21, msg => Dispatcher.BeginInvoke((Action)(() => UpdateStatus(msg))));
            if (string.IsNullOrEmpty(javaExe)) {
                MessageBox.Show(
                    "Resmi Java 21 indirilemedi. İnternet bağlantınızı kontrol edin veya 'Doğrudan (Rust 26.3)' seçin.",
                    "AAE Protokol Köprüsü", MessageBoxButton.OK, MessageBoxImage.Warning
                );
                return null;
            }

            string vpDir = Path.Combine(launcherDataDir, "viaproxy");
            Directory.CreateDirectory(vpDir);
            string vpJar = Path.Combine(vpDir, "ViaProxy.jar");

            if (!File.Exists(vpJar) || new FileInfo(vpJar).Length < 100000) {
                Dispatcher.Invoke(() => UpdateStatus("ViaProxy protokol köprüsü indiriliyor (tek seferlik)..."));
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/5.2");
                    string relJson = wc.DownloadString("https://api.github.com/repos/ViaVersion/ViaProxy/releases/latest");
                    Match mJar = Regex.Match(relJson, "\"browser_download_url\"\\s*:\\s*\"([^\"]+ViaProxy[^\"]*\\.jar)\"");
                    if (!mJar.Success) throw new Exception("GitHub ViaProxy.jar indirme bağlantısı bulunamadı.");
                    wc.DownloadFile(mJar.Groups[1].Value, vpJar);
                }
            }

            StopActiveViaProxy();
            int localPort = GetFreeTcpPort();
            string args = string.Format(
                "-Xmx512M -jar \"{0}\" cli --bind-address 127.0.0.1:{1} --target-address {2}:{3} --target-version {4} --auth-method NONE",
                vpJar, localPort, host, port, targetVer
            );

            activeViaProxyProc = Process.Start(new ProcessStartInfo {
                FileName = javaExe,
                Arguments = args,
                WorkingDirectory = vpDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            // Wait up to 8 seconds for local ViaProxy port to accept TCP connections
            bool ready = false;
            for (int i = 0; i < 40; i++) {
                if (activeViaProxyProc == null || activeViaProxyProc.HasExited) break;
                try {
                    using (TcpClient tc = new TcpClient()) {
                        var ar = tc.BeginConnect("127.0.0.1", localPort, null, null);
                        if (ar.AsyncWaitHandle.WaitOne(150) && tc.Connected) {
                            ready = true;
                            break;
                        }
                    }
                } catch { }
                Thread.Sleep(200);
            }

            if (!ready) {
                StopActiveViaProxy();
                throw new Exception("ViaProxy yerel portu başlatılamadı (Java 17+ kurulu olduğundan emin olun).");
            }

            return "127.0.0.1:" + localPort;
        } catch (Exception ex) {
            Dispatcher.Invoke(() => {
                UpdateStatus("ViaProxy hatası: " + ex.Message);
                MessageBox.Show("Protokol köprüsü başlatılamadı:\n" + ex.Message, "AAE ViaProxy", MessageBoxButton.OK, MessageBoxImage.Warning);
            });
            return null;
        }
    }

    /// <summary>
    /// Installs Fabric Loader + Modrinth optimization suite (Sodium, Lithium, FerriteCore, ImmediatelyFast)
    /// for the selected Java version so legacy Minecraft versions run 4-6x faster.
    /// </summary>
    private void InstallTurboJavaPack() {
        string verId = selectedListVersionId;
        if (string.IsNullOrEmpty(verId) || verId.StartsWith("AAE-Rust")) {
            SetVerStatus("Turbo Java Mod Paketi için listeden bir Java sürümü seçin (örn: 1.21.4, 1.21.1, 1.20.4, 1.20.1).", 0);
            return;
        }
        if (verId == "1.8.9" || verId == "1.12.2") {
            SetVerStatus(verId + " için Fabric/Sodium desteklenmiyor (1.16.5 ve üzeri sürümleri seçin).", 0);
            return;
        }

        Thread t = new Thread(() => {
            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                string mcRoot = Path.Combine(launcherDataDir, "minecraft");
                string baseJar = Path.Combine(mcRoot, "versions", verId, verId + ".jar");
                string baseJson = Path.Combine(mcRoot, "versions", verId, verId + ".json");
                if (!File.Exists(baseJar) || !File.Exists(baseJson)) {
                    SetVerStatus("Önce " + verId + " ana sürümünü 'İndir / Hazırla' ile indirin, sonra Turbo Modları ekleyin.", 0);
                    return;
                }

                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/5.2 (github.com/Abdullaherain0131/AAE-Launcher)");

                    // 1. Resolve latest Fabric Loader for this MC version
                    SetVerStatus("Fabric Loader (" + verId + ") sorgulanıyor...", 10);
                    string loadersJson = wc.DownloadString("https://meta.fabricmc.net/v2/versions/loader/" + verId);
                    Match mLoader = Regex.Match(loadersJson, "\"loader\"\\s*:\\s*\\{[^\\}]*\"version\"\\s*:\\s*\"([^\"]+)\"");
                    if (!mLoader.Success) throw new Exception(verId + " için Fabric Loader bulunamadı.");
                    string loaderVer = mLoader.Groups[1].Value;

                    string profileId = "fabric-" + verId;
                    string fabricDir = Path.Combine(mcRoot, "versions", profileId);
                    Directory.CreateDirectory(fabricDir);
                    SetVerStatus("Fabric profili indiriliyor (" + loaderVer + ")...", 22);
                    string profJson = wc.DownloadString("https://meta.fabricmc.net/v2/versions/loader/" + verId + "/" + loaderVer + "/profile/json");

                    // Copy base jar as fabric-<ver>.jar so our Java launcher sees it cleanly, and merge classpath libs
                    File.Copy(baseJar, Path.Combine(fabricDir, profileId + ".jar"), true);

                    // Download Fabric maven libraries into minecraft/libraries
                    string libRoot = Path.Combine(mcRoot, "libraries");
                    MatchCollection fLibs = Regex.Matches(profJson, "\"name\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"url\"\\s*:\\s*\"([^\"]+)\"");
                    StringBuilder extraArtifacts = new StringBuilder();
                    int done = 0;
                    foreach (Match m in fLibs) {
                        done++;
                        string coords = m.Groups[1].Value;
                        string baseUrl = m.Groups[2].Value.TrimEnd('/') + "/";
                        string[] parts = coords.Split(':');
                        if (parts.Length < 3) continue;
                        string rel = parts[0].Replace('.', '/') + "/" + parts[1] + "/" + parts[2] + "/" + parts[1] + "-" + parts[2] + ".jar";
                        string dst = Path.Combine(libRoot, rel.Replace('/', '\\'));
                        if (!File.Exists(dst)) {
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            try { wc.DownloadFile(baseUrl + rel, dst); } catch { }
                        }
                        extraArtifacts.Append("{\"downloads\":{\"artifact\":{\"path\":\"").Append(rel).Append("\"}}},");
                        SetVerStatus(string.Format("Fabric kütüphaneleri ({0}/{1})...", done, fLibs.Count), 25 + (int)(25.0 * done / Math.Max(1, fLibs.Count)));
                    }

                    // Build merged version json compatible with LaunchJavaEdition (uses Fabric KnotClient + vanilla + Fabric libs)
                    string origJson = File.ReadAllText(baseJson, Encoding.UTF8);
                    string merged = Regex.Replace(origJson, "\"mainClass\"\\s*:\\s*\"[^\"]+\"", "\"mainClass\": \"net.fabricmc.loader.impl.launch.knot.KnotClient\"");
                    int libIdx = merged.IndexOf("\"libraries\"");
                    if (libIdx >= 0) {
                        int arrStart = merged.IndexOf('[', libIdx);
                        if (arrStart >= 0) {
                            merged = merged.Insert(arrStart + 1, extraArtifacts.ToString());
                        }
                    }
                    File.WriteAllText(Path.Combine(fabricDir, profileId + ".json"), merged, Encoding.UTF8);

                    // 2. Download Sodium, Lithium, FerriteCore, ImmediatelyFast into the isolated Fabric profile mods folder!
                    string modsDir = Path.Combine(GetProfileGameDir(profileId), "mods");
                    Directory.CreateDirectory(modsDir);
                    string[] slugs = new[] { "sodium", "lithium", "ferrite-core", "immediatelyfast" };
                    int installedMods = 0;
                    for (int i = 0; i < slugs.Length; i++) {
                        string slug = slugs[i];
                        SetVerStatus("Modrinth'ten indiriliyor: " + slug + " (" + verId + ")...", 55 + i * 11);
                        try {
                            string apiUrl = string.Format(
                                "https://api.modrinth.com/v2/project/{0}/version?loaders=%5B%22fabric%22%5D&game_versions=%5B%22{1}%22%5D",
                                slug, verId
                            );
                            string modJson = wc.DownloadString(apiUrl);
                            Match mUrl = Regex.Match(modJson, "\"url\"\\s*:\\s*\"(https://cdn\\.modrinth\\.com/[^\"]+\\.jar)\"");
                            Match mFile = Regex.Match(modJson, "\"filename\"\\s*:\\s*\"([^\"]+\\.jar)\"");
                            if (mUrl.Success && mFile.Success) {
                                string dstMod = Path.Combine(modsDir, mFile.Groups[1].Value);
                                wc.DownloadFile(mUrl.Groups[1].Value, dstMod);
                                installedMods++;
                            }
                        } catch { }
                    }

                    SetVerStatus(string.Format("AAE Turbo Java hazır! ({0} + {1} performans modu kuruldu: Sodium/Lithium/FerriteCore)", profileId, installedMods), 100);
                    Dispatcher.BeginInvoke((Action)(() => {
                        PopulateVersionsList();
                        RefreshInstalledVersionsDropdown();
                        UpdateStatus("AAE Turbo Java (" + profileId + ") + " + installedMods + " mod hazır!");
                    }));
                }
            } catch (Exception ex) {
                SetVerStatus("Turbo Java kurulum hatası: " + ex.Message, 0);
            }
        });
        t.IsBackground = true;
        t.Start();
    }
}
