using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("AAE Web Installer")]
[assembly: AssemblyDescription("AAE Launcher Online Web Installer (GitHub Releases)")]
[assembly: AssemblyCompany("Abdullah Asim Ersin")]
[assembly: AssemblyProduct("AAE Launcher")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Abdullah Asim Ersin. MIT License.")]
[assembly: AssemblyVersion("4.0.0.0")]

public class AAEWebInstallerForm : Form {
    private TextBox txtRepo;
    private ProgressBar prg;
    private Label lblStatus;
    private Button btnInstall;

    public AAEWebInstallerForm() {
        Text = "AAE Launcher — Online Web Kurulumu v4.0";
        Width = 520; Height = 280;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Color.FromArgb(11, 15, 28);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9.5f);

        Controls.Add(new Label {
            Text = "AAE Launcher Online Kurulum (GitHub Releases)",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = Color.FromArgb(34, 211, 238),
            Location = new Point(20, 18), AutoSize = true
        });
        Controls.Add(new Label {
            Text = "GitHub Deposu (kullanıcı/repo):",
            ForeColor = Color.FromArgb(148, 163, 184),
            Location = new Point(20, 62), AutoSize = true
        });
        txtRepo = new TextBox {
            Text = "Abdullaherain0131/AAE-Launcher",
            Location = new Point(20, 86), Width = 460,
            BackColor = Color.FromArgb(20, 28, 52), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(txtRepo);

        prg = new ProgressBar { Location = new Point(20, 128), Width = 460, Height = 22 };
        Controls.Add(prg);

        lblStatus = new Label {
            Text = "Hazır. En güncel AAE Launcher sürümünü GitHub'dan indirip kurar.",
            ForeColor = Color.FromArgb(203, 213, 225),
            Location = new Point(20, 160), Width = 460, Height = 36
        };
        Controls.Add(lblStatus);

        btnInstall = new Button {
            Text = "İndir ve Kur",
            Location = new Point(340, 200), Width = 140, Height = 34,
            BackColor = Color.FromArgb(109, 40, 217), ForeColor = Color.White, FlatStyle = FlatStyle.Flat
        };
        btnInstall.FlatAppearance.BorderSize = 0;
        btnInstall.Click += (s, e) => StartDownload();
        Controls.Add(btnInstall);
    }

    private void StartDownload() {
        string repo = txtRepo.Text.Trim();
        btnInstall.Enabled = false;
        lblStatus.Text = "GitHub Releases kontrol ediliyor...";
        Task.Run(() => {
            try {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Web-Installer/4.0");
                    string json = wc.DownloadString("https://api.github.com/repos/" + repo + "/releases/latest");
                    Match mUrl = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+AAE-Launcher-Rust\\.exe)\"");
                    if (!mUrl.Success) mUrl = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+AAE-Launcher\\.exe)\"");
                    if (!mUrl.Success) throw new Exception("Release içinde AAE-Launcher-Rust.exe bulunamadı.");
                    string url = mUrl.Groups[1].Value;

                    string installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\HorizonOfflineLauncher");
                    Directory.CreateDirectory(installDir);
                    string target = Path.Combine(installDir, url.EndsWith("Rust.exe") ? "AAE-Launcher-Rust.exe" : "AAE-Launcher.exe");

                    wc.DownloadProgressChanged += (s, ev) => Invoke(new Action(() => {
                        prg.Value = ev.ProgressPercentage;
                        lblStatus.Text = "İndiriliyor... %" + ev.ProgressPercentage;
                    }));
                    wc.DownloadFileTaskAsync(new Uri(url), target).Wait();

                    Invoke(new Action(() => {
                        prg.Value = 100;
                        lblStatus.Text = "Kurulum tamamlandı! AAE Launcher başlatılıyor...";
                        Process.Start(target);
                        Close();
                    }));
                }
            } catch (Exception ex) {
                Invoke(new Action(() => {
                    lblStatus.Text = "Hata: " + ex.Message;
                    btnInstall.Enabled = true;
                }));
            }
        });
    }

    [STAThread]
    public static void Main() {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new AAEWebInstallerForm());
    }
}
