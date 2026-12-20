using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("AAE Launcher Kurulum Sihirbazi")]
[assembly: AssemblyDescription("AAE Launcher ve Minecraft 26.3 Rust Surumu Kurulum Sihirbazi")]
[assembly: AssemblyCompany("Abdullah Asim Ersin")]
[assembly: AssemblyProduct("AAE Launcher")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Abdullah Asim Ersin. Horizon & gerdaroot MIT Lisansi.")]
[assembly: AssemblyVersion("5.1.0.0")]
[assembly: AssemblyFileVersion("5.1.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2", FrameworkDisplayName = ".NET Framework 4.6.2")]

public class AAESetupProgram {
    private static string logPath = Path.Combine(Path.GetTempPath(), "AAE_Setup_LastLog.txt");

    public static void Log(string msg) {
        try {
            File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss") + " | " + msg + Environment.NewLine, Encoding.UTF8);
        } catch { }
    }

    [STAThread]
    public static int Main(string[] args) {
        try {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        } catch { }
        try {
            File.WriteAllText(logPath, "=== AAE Launcher Setup Log ===" + Environment.NewLine, Encoding.UTF8);
        } catch { }

        // Support automated end-to-end verification: AAE-Launcher-Setup.exe --test-extract <targetRoot>
        if (args != null && args.Length >= 2 && args[0] == "--test-extract") {
            try {
                string root = args[1];
                string err = SetupEngine.RunInstall(
                    Path.Combine(root, "launcher"),
                    Path.Combine(root, "launcher-data"),
                    Path.Combine(root, "config"),
                    false, false, false, false,
                    (msg, pct) => Log(pct + "% " + msg)
                );
                if (err != null) {
                    Log("TEST FAILED: " + err);
                    return 1;
                }
                Log("TEST PASSED");
                return 0;
            } catch (Exception ex) {
                Log("TEST EXCEPTION: " + ex.ToString());
                return 2;
            }
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (s, e) => {
            Log("ThreadException: " + e.Exception.ToString());
            MessageBox.Show("Beklenmeyen kurulum hatasi:\n" + e.Exception.Message + "\n\nLog: " + logPath,
                "AAE Kurulum Hatasi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) => {
            Log("UnhandledException: " + e.ExceptionObject);
        };

        try {
            Application.Run(new SetupWizardForm());
            return 0;
        } catch (Exception ex) {
            Log("Fatal Main Exception: " + ex.ToString());
            MessageBox.Show("Kurulum baslatilamadi:\n" + ex.Message + "\n\nLog: " + logPath,
                "AAE Kurulum Hatasi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}

public static class SetupEngine {
    public static string RunInstall(
        string launcherInstallDir,
        string launcherDataDir,
        string configInstallDir,
        bool mkDesktop,
        bool mkDirect,
        bool mkStart,
        bool writeUninstallReg,
        Action<string, int> progress)
    {
        string tempGuidDir = Path.Combine(Path.GetTempPath(), "AAE_Setup_" + Guid.NewGuid().ToString("N"));
        try {
            Directory.CreateDirectory(tempGuidDir);
            string selfExe = Assembly.GetExecutingAssembly().Location;
            string tempZip = Path.Combine(tempGuidDir, "payload.zip");

            progress("Kurulum paketi okunuyor ve SHA-256 dogrulaniyor...", 2);
            byte[] expectedSha;
            long zipOffset, zipLength;

            using (FileStream fs = new FileStream(selfExe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
                if (fs.Length < 56) return "Kurulum dosyasi bozuk veya eksik (boyut yetersiz).";
                fs.Seek(-56, SeekOrigin.End);
                using (BinaryReader br = new BinaryReader(fs, Encoding.ASCII, true)) {
                    expectedSha = br.ReadBytes(32);
                    zipOffset = br.ReadInt64();
                    zipLength = br.ReadInt64();
                    string magic = Encoding.ASCII.GetString(br.ReadBytes(8));
                    if (magic != "AAEZIP01") return "Kurulum paketi imzasi bulunamadi (AAEZIP01 eksik).";
                    if (zipOffset <= 0 || zipLength <= 0 || zipOffset + zipLength > fs.Length - 56)
                        return "Kurulum paketi boyut bilgileri gecersiz.";
                }

                fs.Seek(zipOffset, SeekOrigin.Begin);
                byte[] buf = new byte[1024 * 1024];
                long remaining = zipLength;
                int lastPct = 2;
                using (SHA256 sha = SHA256.Create())
                using (FileStream outZip = new FileStream(tempZip, FileMode.Create, FileAccess.Write, FileShare.None)) {
                    while (remaining > 0) {
                        int toRead = (int)Math.Min(buf.Length, remaining);
                        int read = fs.Read(buf, 0, toRead);
                        if (read <= 0) return "Kurulum paketi beklenmedik sekilde kesildi.";
                        sha.TransformBlock(buf, 0, read, null, 0);
                        outZip.Write(buf, 0, read);
                        remaining -= read;
                        int pct = 2 + (int)(18.0 * (zipLength - remaining) / zipLength);
                        if (pct != lastPct) {
                            lastPct = pct;
                            progress("Paket butunlugu dogrulaniyor (SHA-256)...", pct);
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    byte[] actualSha = sha.Hash;
                    for (int i = 0; i < 32; i++) {
                        if (actualSha[i] != expectedSha[i])
                            return "Paket SHA-256 dogrulamasi basarisiz! Kurulum dosyasi eksik inmis veya bozulmus olabilir.";
                    }
                }
            }

            if (writeUninstallReg) {
                progress("Acik oyun/baslatici surecleri kontrol ediliyor...", 21);
                foreach (string procName in new[] { "horizon-client", "horizon-offline-launcher", "AAE-Launcher", "AAE-Direct-Game", "aae-mouse-lock" }) {
                    foreach (Process p in Process.GetProcessesByName(procName)) {
                        try { p.Kill(); p.WaitForExit(2000); } catch { }
                    }
                }
            }

            string gameVersionDir = Path.Combine(launcherDataDir, @"versions\nightly-2026-11-15-280c0ed");
            Directory.CreateDirectory(launcherInstallDir);
            Directory.CreateDirectory(launcherDataDir);
            Directory.CreateDirectory(gameVersionDir);
            Directory.CreateDirectory(configInstallDir);

            using (ZipArchive archive = ZipFile.OpenRead(tempZip)) {
                int total = archive.Entries.Count;
                int done = 0;
                foreach (ZipArchiveEntry entry in archive.Entries) {
                    done++;
                    if (string.IsNullOrEmpty(entry.Name)) continue;

                    string norm = entry.FullName.Replace('/', '\\');
                    string destPath = null;
                    if (norm.StartsWith(@"launcher\", StringComparison.OrdinalIgnoreCase)) {
                        destPath = Path.Combine(launcherInstallDir, norm.Substring(@"launcher\".Length));
                    } else if (norm.StartsWith(@"launcher-data\", StringComparison.OrdinalIgnoreCase)) {
                        destPath = Path.Combine(launcherDataDir, norm.Substring(@"launcher-data\".Length));
                    } else if (norm.StartsWith(@"config\", StringComparison.OrdinalIgnoreCase)) {
                        destPath = Path.Combine(configInstallDir, norm.Substring(@"config\".Length));
                    } else if (norm.StartsWith(@"game\", StringComparison.OrdinalIgnoreCase)) {
                        destPath = Path.Combine(gameVersionDir, norm.Substring(@"game\".Length));
                    }

                    if (destPath != null) {
                        ExtractEntryLongPath(entry, destPath);
                    }

                    if (done % 200 == 0 || done == total) {
                        int pct = 22 + (int)(73.0 * done / Math.Max(1, total));
                        progress(string.Format("Kuruluyor ({0}/{1}): {2}", done, total, entry.Name), pct);
                    }
                }
            }

            // Verify critical installed files
            string[] required = new[] {
                Path.Combine(launcherInstallDir, "AAE-Launcher.exe"),
                Path.Combine(launcherInstallDir, "AAE-Direct-Game.exe"),
                Path.Combine(launcherInstallDir, "aae-mouse-lock.exe"),
                Path.Combine(launcherInstallDir, "AAE-Uninstall.exe"),
                Path.Combine(gameVersionDir, "horizon-client.exe"),
                Path.Combine(gameVersionDir, "dxcompiler.dll"),
                Path.Combine(gameVersionDir, ".installed"),
                Path.Combine(gameVersionDir, "research-lock.json")
            };
            foreach (string req in required) {
                if (!File.Exists(req)) return "Kurulum dogrulama hatasi - eksik dosya: " + req;
            }

            if (mkDesktop || mkDirect || mkStart) {
                progress("Kisayollar olusturuluyor...", 97);
                string icoPath = Path.Combine(launcherInstallDir, "AAE.ico");
                string launcherExe = Path.Combine(launcherInstallDir, "AAE-Launcher.exe");
                string directExe = Path.Combine(launcherInstallDir, "AAE-Direct-Game.exe");
                string uninstallExe = Path.Combine(launcherInstallDir, "AAE-Uninstall.exe");
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string startMenu = Path.Combine(appData, @"Microsoft\Windows\Start Menu\Programs\AAE Launcher");

                if (mkDesktop)
                    TryCreateShortcut(Path.Combine(desktop, "AAE Launcher.lnk"), launcherExe, launcherInstallDir, icoPath, "AAE Launcher - Abdullah Asim Ersin");
                if (mkDirect)
                    TryCreateShortcut(Path.Combine(desktop, "AAE Direct Play.lnk"), directExe, configInstallDir, icoPath, "AAE Direct Play - Hizli Baslat");
                if (mkStart) {
                    Directory.CreateDirectory(startMenu);
                    TryCreateShortcut(Path.Combine(startMenu, "AAE Launcher.lnk"), launcherExe, launcherInstallDir, icoPath, "AAE Launcher");
                    TryCreateShortcut(Path.Combine(startMenu, "AAE Direct Play.lnk"), directExe, configInstallDir, icoPath, "AAE Direct Play");
                    TryCreateShortcut(Path.Combine(startMenu, "AAE Kaldir.lnk"), uninstallExe, launcherInstallDir, icoPath, "AAE Launcher Kaldirici");
                }
            }

            if (writeUninstallReg) {
                progress("Windows kaldirici kaydi ekleniyor...", 99);
                string icoPath = Path.Combine(launcherInstallDir, "AAE.ico");
                string uninstallExe = Path.Combine(launcherInstallDir, "AAE-Uninstall.exe");
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\AAELauncher")) {
                    key.SetValue("DisplayName", "AAE Launcher v5.1 (Minecraft Rust & Java)");
                    key.SetValue("DisplayVersion", "5.1.0");
                    key.SetValue("Publisher", "Abdullah Asim Ersin");
                    key.SetValue("DisplayIcon", icoPath);
                    key.SetValue("InstallLocation", launcherInstallDir);
                    key.SetValue("UninstallString", "\"" + uninstallExe + "\"");
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }

            progress("Kurulum basariyla tamamlandi!", 100);
            return null;
        } catch (Exception ex) {
            AAESetupProgram.Log("Install exception: " + ex.ToString());
            return ex.Message;
        } finally {
            try {
                if (Directory.Exists(tempGuidDir)) Directory.Delete(tempGuidDir, true);
            } catch { }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition,
        uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    private static string ToExtendedPath(string path) {
        if (path.StartsWith(@"\\?\")) return path;
        return @"\\?\" + path;
    }

    private static void EnsureDirLongPath(string dir) {
        if (string.IsNullOrEmpty(dir)) return;
        string ext = ToExtendedPath(dir);
        if (CreateDirectoryW(ext, IntPtr.Zero)) return;
        int err = Marshal.GetLastWin32Error();
        if (err == 183) return; // ERROR_ALREADY_EXISTS
        // Recursively create parent
        int idx = dir.LastIndexOf('\\');
        if (idx > 2) {
            EnsureDirLongPath(dir.Substring(0, idx));
            CreateDirectoryW(ext, IntPtr.Zero);
        }
    }

    private static void ExtractEntryLongPath(ZipArchiveEntry entry, string destPath) {
        int idx = destPath.LastIndexOf('\\');
        if (idx > 2) EnsureDirLongPath(destPath.Substring(0, idx));
        string ext = ToExtendedPath(destPath);
        const uint GENERIC_WRITE = 0x40000000;
        const uint CREATE_ALWAYS = 2;
        const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        using (SafeFileHandle handle = CreateFileW(ext, GENERIC_WRITE, 0, IntPtr.Zero, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero)) {
            if (handle.IsInvalid) {
                throw new IOException("Dosya yazilamadi (" + Marshal.GetLastWin32Error() + "): " + destPath);
            }
            using (FileStream fs = new FileStream(handle, FileAccess.Write))
            using (Stream src = entry.Open()) {
                src.CopyTo(fs);
            }
        }
    }

    private static void TryCreateShortcut(string shortcutPath, string target, string workDir, string icon, string desc) {
        try {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            Type scType = sc.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { icon + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
        } catch (Exception ex) {
            AAESetupProgram.Log("Shortcut warning (" + shortcutPath + "): " + ex.Message);
        }
    }
}

public class SetupWizardForm : Form {
    private Panel pnlWelcome, pnlOptions, pnlProgress, pnlFinish;
    private CheckBox chkDesktop, chkDirect, chkStartMenu, chkLaunchNow;
    private ProgressBar prgBar;
    private Label lblStatus, lblPercent;
    private Button btnBack, btnNext, btnCancel;
    private int step = 1;
    private string installedLauncherExe = "";

    public SetupWizardForm() {
        Text = "AAE Launcher Kurulum Sihirbazi";
        ClientSize = new Size(660, 440);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(245, 246, 248);
        Font = new Font("Segoe UI", 9.5f);

        try {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("AAE.ico")) {
                if (s != null) {
                    using (MemoryStream ms = new MemoryStream()) {
                        s.CopyTo(ms);
                        ms.Position = 0;
                        Icon = new Icon(ms);
                    }
                }
            }
        } catch { }

        BuildUI();
        ShowStep(1);
    }

    private void BuildUI() {
        // Left Sidebar Banner
        Panel leftPanel = new Panel {
            Left = 0, Top = 0, Width = 190, Height = 440,
            BackColor = Color.FromArgb(18, 22, 36)
        };

        try {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("AAE-Logo.png")) {
                if (s != null) {
                    MemoryStream ms = new MemoryStream();
                    s.CopyTo(ms);
                    ms.Position = 0;
                    PictureBox pb = new PictureBox {
                        Image = Image.FromStream(ms),
                        SizeMode = PictureBoxSizeMode.Zoom,
                        Left = 50, Top = 48, Width = 90, Height = 90,
                        BackColor = Color.Transparent
                    };
                    leftPanel.Controls.Add(pb);
                }
            }
        } catch { }

        leftPanel.Controls.Add(new Label {
            Text = "AAE LAUNCHER",
            ForeColor = Color.FromArgb(0, 235, 255),
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            Left = 10, Top = 152, Width = 170, Height = 28,
            TextAlign = ContentAlignment.MiddleCenter
        });
        leftPanel.Controls.Add(new Label {
            Text = "Minecraft 26.3 Rust\nVulkan & DirectX 12",
            ForeColor = Color.Silver,
            Font = new Font("Segoe UI", 9f),
            Left = 10, Top = 184, Width = 170, Height = 38,
            TextAlign = ContentAlignment.MiddleCenter
        });
        leftPanel.Controls.Add(new Label {
            Text = "Gelistirici:\nAbdullah Asim Ersin\n\n© 2026 Tum Haklari Saklidir\nHorizon & gerdaroot (MIT)",
            ForeColor = Color.Gray,
            Font = new Font("Segoe UI", 8f),
            Left = 10, Top = 330, Width = 170, Height = 90,
            TextAlign = ContentAlignment.MiddleCenter
        });
        Controls.Add(leftPanel);

        // Step 1: Welcome
        pnlWelcome = new Panel { Left = 205, Top = 16, Width = 440, Height = 355 };
        pnlWelcome.Controls.Add(new Label {
            Text = "AAE Launcher Kurulum Sihirbazina Hos Geldiniz",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = Color.FromArgb(25, 25, 30),
            Left = 0, Top = 4, Width = 435, Height = 52
        });
        pnlWelcome.Controls.Add(new Label {
            Text = "Bu sihirbaz, AAE Launcher ve yuksek FPS'li Minecraft 26.3 Rust surumunu Windows 10 / 11 bilgisayariniza tam uyumlu olarak kuracaktir.\n\n" +
                   "• 100% Cevrimdisi (Herkes kendi kullanici adini olusturabilir)\n" +
                   "• 4.962 orijinal ses, muzik, font ve dil paketi dahil\n" +
                   "• Vulkan + DirectX 12 (dxcompiler.dll) destegi dahil\n" +
                   "• Hz kilitsiz Immediate FPS, PvP HUD, Zoom ve Fullbright\n" +
                   "• SHA-256 butunluk dogrulamasi ve tam kaldirici destegi\n\n" +
                   "Devam etmek icin Ileri dugmesine tiklayin.",
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = Color.FromArgb(55, 55, 65),
            Left = 0, Top = 64, Width = 435, Height = 260
        });
        Controls.Add(pnlWelcome);

        // Step 2: Options
        pnlOptions = new Panel { Left = 205, Top = 16, Width = 440, Height = 355, Visible = false };
        pnlOptions.Controls.Add(new Label {
            Text = "Kurulum Secenekleri ve Kisayollar",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            Left = 0, Top = 4, Width = 435, Height = 30
        });
        string targetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\HorizonOfflineLauncher");
        pnlOptions.Controls.Add(new Label {
            Text = "Kurulum Klasoru:\n" + targetDir,
            ForeColor = Color.DimGray,
            Font = new Font("Segoe UI", 8.5f),
            Left = 0, Top = 42, Width = 435, Height = 40
        });
        chkDesktop = new CheckBox { Text = "Masaustu Kisayolu Olustur (AAE Launcher)", Checked = true, Left = 4, Top = 100, Width = 420, Height = 26 };
        chkDirect = new CheckBox { Text = "Masaustu Hizli Baslat Kisayolu Olustur (AAE Direct Play)", Checked = true, Left = 4, Top = 132, Width = 420, Height = 26 };
        chkStartMenu = new CheckBox { Text = "Baslat Menusune Kisayol ve Kaldirici Ekle", Checked = true, Left = 4, Top = 164, Width = 420, Height = 26 };
        pnlOptions.Controls.Add(chkDesktop);
        pnlOptions.Controls.Add(chkDirect);
        pnlOptions.Controls.Add(chkStartMenu);
        Controls.Add(pnlOptions);

        // Step 3: Progress
        pnlProgress = new Panel { Left = 205, Top = 16, Width = 440, Height = 355, Visible = false };
        pnlProgress.Controls.Add(new Label {
            Text = "AAE Launcher Kuruluyor...",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            Left = 0, Top = 95, Width = 435, Height = 30
        });
        lblStatus = new Label { Text = "Hazirlaniyor...", Left = 0, Top = 135, Width = 435, Height = 24, AutoEllipsis = true };
        prgBar = new ProgressBar { Left = 0, Top = 165, Width = 430, Height = 24, Minimum = 0, Maximum = 100 };
        lblPercent = new Label { Text = "%0", ForeColor = Color.DimGray, Left = 0, Top = 195, Width = 120, Height = 22 };
        pnlProgress.Controls.Add(lblStatus);
        pnlProgress.Controls.Add(prgBar);
        pnlProgress.Controls.Add(lblPercent);
        Controls.Add(pnlProgress);

        // Step 4: Finish
        pnlFinish = new Panel { Left = 205, Top = 16, Width = 440, Height = 355, Visible = false };
        pnlFinish.Controls.Add(new Label {
            Text = "Kurulum Basariyla Tamamlandi!",
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(0, 145, 60),
            Left = 0, Top = 10, Width = 435, Height = 34
        });
        pnlFinish.Controls.Add(new Label {
            Text = "AAE Launcher ve Minecraft 26.3 Rust surumu bilgisayariniza basariyla kuruldu ve tum dosyalar SHA-256 ile dogrulandi.\n\n" +
                   "• Baslaticidan istediginiz cevrimdisi kullanici adini ekleyebilirsiniz.\n" +
                   "• Istediginiz zaman Windows Ayarlar / Uygulamalar uzerinden kaldirabilirsiniz.\n\n" +
                   "Cikmak icin Son dugmesine tiklayin.",
            Left = 0, Top = 56, Width = 435, Height = 160
        });
        chkLaunchNow = new CheckBox { Text = "AAE Launcher'i simdi baslat", Checked = true, Left = 4, Top = 225, Width = 300, Height = 26 };
        pnlFinish.Controls.Add(chkLaunchNow);
        Controls.Add(pnlFinish);

        // Bottom Bar
        Panel sep = new Panel { Left = 190, Top = 382, Width = 470, Height = 1, BackColor = Color.LightGray };
        Controls.Add(sep);

        btnBack = new Button { Text = "< Geri", Left = 375, Top = 396, Width = 82, Height = 30, Enabled = false };
        btnBack.Click += (s, e) => Navigate(-1);

        btnNext = new Button { Text = "Ileri >", Left = 465, Top = 396, Width = 86, Height = 30, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        btnNext.Click += (s, e) => Navigate(1);

        btnCancel = new Button { Text = "Iptal", Left = 560, Top = 396, Width = 82, Height = 30 };
        btnCancel.Click += (s, e) => Close();

        Controls.Add(btnBack);
        Controls.Add(btnNext);
        Controls.Add(btnCancel);
    }

    private void ShowStep(int s) {
        step = s;
        pnlWelcome.Visible = (s == 1);
        pnlOptions.Visible = (s == 2);
        pnlProgress.Visible = (s == 3);
        pnlFinish.Visible = (s == 4);

        btnBack.Enabled = (s == 2);
        if (s == 1) { btnNext.Text = "Ileri >"; btnNext.Enabled = true; btnCancel.Enabled = true; }
        else if (s == 2) { btnNext.Text = "Kur"; btnNext.Enabled = true; btnCancel.Enabled = true; }
        else if (s == 3) { btnBack.Enabled = false; btnNext.Enabled = false; btnCancel.Enabled = false; }
        else if (s == 4) { btnBack.Enabled = false; btnNext.Text = "Son"; btnNext.Enabled = true; btnCancel.Enabled = false; }
    }

    private void Navigate(int dir) {
        if (step == 2 && dir == 1) {
            bool d1 = chkDesktop.Checked, d2 = chkDirect.Checked, d3 = chkStartMenu.Checked;
            ShowStep(3);
            Thread t = new Thread(() => {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string launcherDir = Path.Combine(localAppData, @"Programs\HorizonOfflineLauncher");
                installedLauncherExe = Path.Combine(launcherDir, "AAE-Launcher.exe");

                string err = SetupEngine.RunInstall(
                    launcherDir,
                    Path.Combine(appData, "horizon-launcher"),
                    Path.Combine(appData, "horizon"),
                    d1, d2, d3, true,
                    (msg, pct) => {
                        if (IsHandleCreated && !IsDisposed) {
                            BeginInvoke((Action)(() => {
                                lblStatus.Text = msg;
                                prgBar.Value = Math.Max(0, Math.Min(100, pct));
                                lblPercent.Text = "%" + pct;
                            }));
                        }
                    }
                );

                if (IsHandleCreated && !IsDisposed) {
                    BeginInvoke((Action)(() => {
                        if (err != null) {
                            MessageBox.Show("Kurulum basarisiz oldu:\n" + err + "\n\nLog: " + Path.Combine(Path.GetTempPath(), "AAE_Setup_LastLog.txt"),
                                "AAE Kurulum Hatasi", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            Close();
                        } else {
                            ShowStep(4);
                        }
                    }));
                }
            });
            t.IsBackground = true;
            t.Start();
            return;
        }

        if (step == 4) {
            if (chkLaunchNow.Checked && File.Exists(installedLauncherExe)) {
                try {
                    Process.Start(new ProcessStartInfo {
                        FileName = installedLauncherExe,
                        WorkingDirectory = Path.GetDirectoryName(installedLauncherExe)
                    });
                } catch { }
            }
            Close();
            return;
        }
        ShowStep(step + dir);
    }
}
