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
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;

public partial class AAELauncherWindow : Window {
    // v8.0 State
    private string customBgPath = "";
    private bool enableDiscordRpc = true;

    // v8.0 Controls
    private Image shellBgImage;
    private Border shellBgScrim;
    private ToggleButton cbDiscordRpc;
    private TextBlock lblDiskCleanStatus, lblBgStatus, lblPackStatus, lblToolsPlaytime;
    private TextBox txtInviteCode;

    // 3D Wardrobe Viewer State
    private Viewport3D skinViewport3D;
    private Model3DGroup characterModelGroup;
    private AxisAngleRotation3D charYawRotation;
    private DispatcherTimer spinTimer3D;
    private bool isDragging3D = false;
    private Point lastDragPoint3D;
    private bool showingBackView3D = false;

    // =========================================================================
    // 1. INTERACTIVE 3D SPINNING SKIN & CAPE VIEWER (Pure WPF Viewport3D)
    // =========================================================================
    private UIElement Build3DSkinViewerPanel() {
        Border stage = new Border {
            Height = 365,
            CornerRadius = new CornerRadius(14),
            BorderBrush = BrushFrom("#2C3B66"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Cursor = Cursors.Hand
        };
        stage.Background = new RadialGradientBrush(
            Color.FromRgb(28, 34, 68),
            Color.FromRgb(9, 13, 24)
        );

        Grid stageGrid = new Grid();

        skinViewport3D = new Viewport3D { ClipToBounds = true };
        PerspectiveCamera cam = new PerspectiveCamera {
            Position = new Point3D(0, 0.05, 6.2),
            LookDirection = new Vector3D(0, -0.02, -1),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 35
        };
        skinViewport3D.Camera = cam;

        Model3DGroup sceneGroup = new Model3DGroup();
        sceneGroup.Children.Add(new AmbientLight(Color.FromRgb(185, 195, 220)));
        sceneGroup.Children.Add(new DirectionalLight(Color.FromRgb(255, 255, 255), new Vector3D(-0.4, -0.6, -1.0)));
        sceneGroup.Children.Add(new DirectionalLight(Color.FromRgb(110, 175, 255), new Vector3D(0.8, 0.2, 0.7)));

        characterModelGroup = new Model3DGroup();
        charYawRotation = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 26);
        characterModelGroup.Transform = new RotateTransform3D(charYawRotation);
        sceneGroup.Children.Add(characterModelGroup);

        skinViewport3D.Children.Add(new ModelVisual3D { Content = sceneGroup });
        stageGrid.Children.Add(skinViewport3D);

        // Mouse drag rotation
        stage.MouseLeftButtonDown += (s, e) => {
            isDragging3D = true;
            lastDragPoint3D = e.GetPosition(stage);
            stage.CaptureMouse();
        };
        stage.MouseMove += (s, e) => {
            if (!isDragging3D || charYawRotation == null) return;
            Point cur = e.GetPosition(stage);
            double dx = cur.X - lastDragPoint3D.X;
            lastDragPoint3D = cur;
            charYawRotation.Angle = (charYawRotation.Angle + dx * 0.85) % 360.0;
        };
        stage.MouseLeftButtonUp += (s, e) => {
            isDragging3D = false;
            stage.ReleaseMouseCapture();
        };

        // Overlay Hint & Flip Button
        TextBlock hint = new TextBlock {
            Text = "360° döndürmek için sürükle",
            FontSize = 10.5, Foreground = TextMuted,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(12, 0, 0, 10), IsHitTestVisible = false
        };
        stageGrid.Children.Add(hint);

        Button btnFlip = MakeIconActionButton("Pelerini Gör / Önü Gör", BrushFrom("#1B2547"), AccentCyan, 174, 28);
        btnFlip.HorizontalAlignment = HorizontalAlignment.Right;
        btnFlip.VerticalAlignment = VerticalAlignment.Bottom;
        btnFlip.Margin = new Thickness(0, 0, 10, 8);
        btnFlip.Click += (s, e) => {
            showingBackView3D = !showingBackView3D;
            if (charYawRotation != null) charYawRotation.Angle = showingBackView3D ? 196 : 26;
        };
        stageGrid.Children.Add(btnFlip);

        stage.Child = stageGrid;

        // Gentle auto-spin timer (only spins when Wardrobe is visible and user is not dragging)
        spinTimer3D = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        spinTimer3D.Tick += (s, e) => {
            if (viewWardrobe != null && viewWardrobe.Visibility == Visibility.Visible && !isDragging3D && charYawRotation != null) {
                charYawRotation.Angle = (charYawRotation.Angle + 0.75) % 360.0;
            }
        };
        spinTimer3D.Start();

        Rebuild3DCharacterMesh();
        return stage;
    }

    private void Rebuild3DCharacterMesh() {
        if (characterModelGroup == null) return;
        characterModelGroup.Children.Clear();

        BitmapSource skinBmp = LoadBitmapSourceSafe(Path.Combine(gameDir, @"skins\PROAAE.png"));
        BitmapSource capeBmp = LoadBitmapSourceSafe(Path.Combine(gameDir, @"capes\AAE_Cape.png"));
        bool isSlim = (skinModel == "slim");
        bool isModern64 = (skinBmp != null && skinBmp.PixelHeight >= 64);

        double u = 0.085; // 1 Minecraft pixel = 0.085 3D units
        double armW = (isSlim ? 3 : 4) * u;
        double armPxW = isSlim ? 3 : 4;

        // Head (8x8x8) centered at Y = +1.02
        AddMinecraftBox(characterModelGroup, skinBmp, 0, 12 * u, 0, 8 * u, 8 * u, 8 * u,
            8, 8, 8, 8,   // front
            24, 8, 8, 8,  // back
            0, 8, 8, 8,   // right
            16, 8, 8, 8,  // left
            8, 0, 8, 8,   // top
            16, 0, 8, 8); // bottom

        // Torso (8x12x4) centered at Y = +2*u
        AddMinecraftBox(characterModelGroup, skinBmp, 0, 2 * u, 0, 8 * u, 12 * u, 4 * u,
            20, 20, 8, 12,
            32, 20, 8, 12,
            16, 20, 4, 12,
            28, 20, 4, 12,
            20, 16, 8, 4,
            28, 16, 8, 4);

        // Right Arm
        double armOffset = 4 * u + armW * 0.5;
        AddMinecraftBox(characterModelGroup, skinBmp, -armOffset, 2 * u, 0, armW, 12 * u, 4 * u,
            44, 20, (int)armPxW, 12,
            44 + (int)armPxW + 4, 20, (int)armPxW, 12,
            40, 20, 4, 12,
            44 + (int)armPxW, 20, 4, 12,
            44, 16, (int)armPxW, 4,
            44 + (int)armPxW, 16, (int)armPxW, 4);

        // Left Arm
        int laX = isModern64 ? 36 : 44;
        int laY = isModern64 ? 52 : 20;
        int laTopY = isModern64 ? 48 : 16;
        AddMinecraftBox(characterModelGroup, skinBmp, armOffset, 2 * u, 0, armW, 12 * u, 4 * u,
            laX, laY, (int)armPxW, 12,
            laX + (int)armPxW + 4, laY, (int)armPxW, 12,
            laX - 4, laY, 4, 12,
            laX + (int)armPxW, laY, 4, 12,
            laX, laTopY, (int)armPxW, 4,
            laX + (int)armPxW, laTopY, (int)armPxW, 4);

        // Right Leg (4x12x4)
        AddMinecraftBox(characterModelGroup, skinBmp, -2 * u, -10 * u, 0, 4 * u, 12 * u, 4 * u,
            4, 20, 4, 12,
            12, 20, 4, 12,
            0, 20, 4, 12,
            8, 20, 4, 12,
            4, 16, 4, 4,
            8, 16, 4, 4);

        // Left Leg (4x12x4)
        int llX = isModern64 ? 20 : 4;
        int llY = isModern64 ? 52 : 20;
        int llTopY = isModern64 ? 48 : 16;
        AddMinecraftBox(characterModelGroup, skinBmp, 2 * u, -10 * u, 0, 4 * u, 12 * u, 4 * u,
            llX, llY, 4, 12,
            llX + 8, llY, 4, 12,
            llX - 4, llY, 4, 12,
            llX + 4, llY, 4, 12,
            llX, llTopY, 4, 4,
            llX + 4, llTopY, 4, 4);

        // Tilted AAE Back Cape (10x16x1)
        if (capeBmp != null) {
            Model3DGroup capeGroup = new Model3DGroup();
            AddMinecraftBox(capeGroup, capeBmp, 0, 0, -2.8 * u, 10 * u, 16 * u, 0.9 * u,
                12, 1, 10, 16, // inner (front)
                1, 1, 10, 16,  // outer (back — main cape design!)
                0, 1, 1, 16,
                11, 1, 1, 16,
                1, 0, 10, 1,
                11, 0, 10, 1);
            Transform3DGroup ct = new Transform3DGroup();
            ct.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 12), new Point3D(0, 8 * u, -2.5 * u)));
            capeGroup.Transform = ct;
            characterModelGroup.Children.Add(capeGroup);
        }
    }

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

    private static Material MakeFaceMaterial(BitmapSource tex, int px, int py, int pw, int ph) {
        if (tex == null) {
            return new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(100, 116, 155)));
        }
        try {
            int x = Math.Max(0, Math.Min(tex.PixelWidth - 1, px));
            int y = Math.Max(0, Math.Min(tex.PixelHeight - 1, py));
            int w = Math.Max(1, Math.Min(pw, tex.PixelWidth - x));
            int h = Math.Max(1, Math.Min(ph, tex.PixelHeight - y));
            CroppedBitmap crop = new CroppedBitmap(tex, new Int32Rect(x, y, w, h));
            crop.Freeze();
            ImageBrush br = new ImageBrush(crop) {
                Stretch = Stretch.Fill,
                TileMode = TileMode.None
            };
            RenderOptions.SetBitmapScalingMode(br, BitmapScalingMode.NearestNeighbor);
            br.Freeze();
            return new DiffuseMaterial(br);
        } catch {
            return new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(100, 116, 155)));
        }
    }

    private static void AddQuad(Model3DGroup group, Point3D p0, Point3D p1, Point3D p2, Point3D p3, Material mat) {
        MeshGeometry3D mesh = new MeshGeometry3D();
        mesh.Positions.Add(p0);
        mesh.Positions.Add(p1);
        mesh.Positions.Add(p2);
        mesh.Positions.Add(p3);
        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(1, 0));
        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(1); mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(3);
        GeometryModel3D model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        group.Children.Add(model);
    }

    private static void AddMinecraftBox(
        Model3DGroup g, BitmapSource tex,
        double cx, double cy, double cz, double sx, double sy, double sz,
        int fx, int fy, int fw, int fh,
        int bx, int by, int bw, int bh,
        int rx, int ry, int rw, int rh,
        int lx, int ly, int lw, int lh,
        int tx, int ty, int tw, int th,
        int btx, int bty, int btw, int bth) {

        double x0 = cx - sx * 0.5, x1 = cx + sx * 0.5;
        double y0 = cy - sy * 0.5, y1 = cy + sy * 0.5;
        double z0 = cz - sz * 0.5, z1 = cz + sz * 0.5;

        // Front (+Z)
        AddQuad(g, new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(x0, y1, z1), MakeFaceMaterial(tex, fx, fy, fw, fh));
        // Back (-Z)
        AddQuad(g, new Point3D(x1, y0, z0), new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0), MakeFaceMaterial(tex, bx, by, bw, bh));
        // Right (-X)
        AddQuad(g, new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1), new Point3D(x0, y1, z0), MakeFaceMaterial(tex, rx, ry, rw, rh));
        // Left (+X)
        AddQuad(g, new Point3D(x1, y0, z1), new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1), MakeFaceMaterial(tex, lx, ly, lw, lh));
        // Top (+Y)
        AddQuad(g, new Point3D(x0, y1, z1), new Point3D(x1, y1, z1), new Point3D(x1, y1, z0), new Point3D(x0, y1, z0), MakeFaceMaterial(tex, tx, ty, tw, th));
        // Bottom (-Y)
        AddQuad(g, new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1), MakeFaceMaterial(tex, btx, bty, btw, bth));
    }

    // =========================================================================
    // 2. ONE-CLICK CURATED MODPACKS ("AAE Hazır Paketler")
    // =========================================================================
    private Border BuildCuratedModpacksCard() {
        Border card = MakeToolsCard("AAE HAZIR MOD PAKETLERİ (TEK TIKLA KURULUM)");
        card.Margin = new Thickness(0, 0, 0, 12);
        StackPanel sp = (StackPanel)card.Child;

        sp.Children.Add(new TextBlock {
            Text = "Aşağıdaki sürüm kutusundan Java sürümünü seç (1.21.4 – 1.20.1), ardından tek tıkla hazır paketi kur:",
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
            Text = "Hazır paketler ilgili sürümün izole mod klasörüne (profiles\\fabric-sürüm\\mods) kurulur.",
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
                    wc.Headers.Add("User-Agent", "AAE-Launcher/8.0 (github.com/Abdullaherain0131/AAE-Launcher)");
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

    // =========================================================================
    // 6. FRIEND SERVER INVITE CODE ROW (in Sunucular)
    // =========================================================================
    private UIElement BuildInviteCodeBar() {
        Border bar = new Border {
            Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11), Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 10, 0, 0)
        };
        Grid g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        TextBlock lbl = new TextBlock {
            Text = "Davet Kodu:", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = AccentCyan,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
        };
        txtInviteCode = new TextBox {
            Height = 32, Text = "aae://mc.mineberry.org", Style = (Style)themeDict["ModernTextBox"],
            Margin = new Thickness(0, 0, 8, 0)
        };
        Button btnJoinCode = MakeIconActionButton("Davetle Katıl", AccentGreen, Brushes.White, 118, 32);
        btnJoinCode.Margin = new Thickness(0, 0, 6, 0);
        btnJoinCode.Click += (s, e) => {
            string raw = (txtInviteCode.Text ?? "").Trim();
            if (raw.StartsWith("aae://", StringComparison.OrdinalIgnoreCase)) raw = raw.Substring(6).Trim();
            if (string.IsNullOrWhiteSpace(raw)) { UpdateStatus("Lütfen geçerli bir davet kodu veya IP girin."); return; }
            LaunchSelectedVersion(raw, tglNetBoost != null && tglNetBoost.IsChecked == true);
        };

        Button btnCopyCode = MakeIconActionButton("Davet Kopyala", BgCardAlt, TextPrimary, 118, 32);
        btnCopyCode.Click += (s, e) => {
            string target = !string.IsNullOrEmpty(selectedServerIp) ? selectedServerIp : "mc.mineberry.org";
            string code = "aae://" + target;
            try { Clipboard.SetText(code); } catch { }
            txtInviteCode.Text = code;
            UpdateStatus("Arkadaş davet kodu kopyalandı: " + code);
        };

        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(txtInviteCode, 1);
        Grid.SetColumn(btnJoinCode, 2);
        Grid.SetColumn(btnCopyCode, 3);
        g.Children.Add(lbl);
        g.Children.Add(txtInviteCode);
        g.Children.Add(btnJoinCode);
        g.Children.Add(btnCopyCode);
        bar.Child = g;
        return bar;
    }
}
