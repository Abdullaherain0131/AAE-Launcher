using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

public partial class AAELauncherWindow : Window {
    // =========================================================================
    // RAZOR-SHARP PIXEL-PERFECT 3D SKIN & CAPE VIEWER (v9.0)
    // Pure .NET 4.6.2 WPF Media3D + System.Drawing (Zero External DLLs)
    // =========================================================================
    private sealed class CrispTextureAsset {
        public BitmapSource Upscaled;
        public int OrigWidth;
        public int OrigHeight;
        public int LogicalWidth;
        public int LogicalHeight;
        public byte[] AlphaPixels;
    }

    // 3D Stage & Scene Graph
    private Viewport3D sv3dViewport;
    private PerspectiveCamera sv3dCamera;
    private Model3DGroup sv3dCharacterYawGroup;
    private Model3DGroup sv3dOpaqueGroup;
    private Model3DGroup sv3dOverlayGroup;

    // Interactive Camera & Rig Transforms
    private AxisAngleRotation3D sv3dYawRot;
    private AxisAngleRotation3D sv3dPitchRot;
    private TranslateTransform3D sv3dBodyBounce;

    // Animated Limb Transforms (shared by base layer & 2nd overlay layer)
    private AxisAngleRotation3D sv3dHeadYawRot;
    private AxisAngleRotation3D sv3dHeadPitchRot;
    private AxisAngleRotation3D sv3dRightArmSwingRot;
    private AxisAngleRotation3D sv3dLeftArmSwingRot;
    private AxisAngleRotation3D sv3dRightArmOutRot;
    private AxisAngleRotation3D sv3dLeftArmOutRot;
    private AxisAngleRotation3D sv3dRightLegSwingRot;
    private AxisAngleRotation3D sv3dLeftLegSwingRot;
    private AxisAngleRotation3D sv3dCapeTiltRot;

    // Overlay UI Controls
    private Button sv3dBtnWalk;
    private Button sv3dBtnLayer;
    private Button sv3dBtnFlip;
    private TextBlock sv3dModelBadgeText;

    // Animation & Interaction State
    private DispatcherTimer sv3dTimer;
    private Stopwatch sv3dClock;
    private double sv3dLastTickSec = 0.0;
    private double sv3dWalkPhase = 0.0;
    private double sv3dIdlePhase = 0.0;
    private double sv3dWalkBlend = 1.0;

    private bool sv3dIsWalking = true;
    private bool sv3dShowSecondLayer = true;
    private bool sv3dIsDragging = false;
    private Point sv3dLastDragPos;

    private double sv3dCurrentZoom = 6.70;
    private double sv3dTargetZoom = 6.70;
    private double sv3dAutoSpinPauseSec = 0.0;

    private bool sv3dFlipAnimating = false;
    private double sv3dFlipStartYaw = 0.0;
    private double sv3dFlipDeltaYaw = 0.0;
    private double sv3dFlipElapsedSec = 0.0;
    private bool sv3dLastShowingBack = false;

    private const double Sv3dUnit = 0.085; // 1 Minecraft pixel = 0.085 3D units

    // =========================================================================
    // PUBLIC/PARTIAL INTEGRATION CONTRACT
    // =========================================================================
    private UIElement CreateCrisp3DSkinViewer() {
        Border stage = new Border {
            Height = 365,
            CornerRadius = new CornerRadius(14),
            BorderBrush = BrushFrom("#2C3B66"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true
        };

        RadialGradientBrush studioBg = new RadialGradientBrush {
            GradientOrigin = new Point(0.5, 0.42),
            Center = new Point(0.5, 0.45),
            RadiusX = 0.74,
            RadiusY = 0.76
        };
        studioBg.GradientStops.Add(new GradientStop(Color.FromRgb(36, 45, 86), 0.0));
        studioBg.GradientStops.Add(new GradientStop(Color.FromRgb(17, 23, 47), 0.56));
        studioBg.GradientStops.Add(new GradientStop(Color.FromRgb(8, 11, 22), 1.0));
        studioBg.Freeze();
        stage.Background = studioBg;

        Grid stageGrid = new Grid();

        // Dedicated interactive viewport host (keeps drag/wheel isolated from bottom button clicks)
        Grid viewportHost = new Grid {
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand
        };

        sv3dViewport = new Viewport3D { ClipToBounds = true };
        sv3dCurrentZoom = 6.70;
        sv3dTargetZoom = 6.70;

        sv3dCamera = new PerspectiveCamera {
            Position = new Point3D(0, 0.20, sv3dCurrentZoom),
            LookDirection = new Vector3D(0, -0.040, -1),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 34
        };
        sv3dViewport.Camera = sv3dCamera;

        // 3-Point Calibrated Studio Lighting (rich contrast, pure colors, zero white clipping)
        Model3DGroup sceneGroup = new Model3DGroup();
        sceneGroup.Children.Add(new AmbientLight(Color.FromRgb(134, 136, 144)));
        sceneGroup.Children.Add(new DirectionalLight(
            Color.FromRgb(134, 130, 122),
            new Vector3D(0.28, -0.52, -0.81) // Warm studio key light
        ));
        sceneGroup.Children.Add(new DirectionalLight(
            Color.FromRgb(58, 114, 142),
            new Vector3D(-0.78, -0.18, 0.60) // Cool cyan studio rim light
        ));

        // Pitch Turntable Group (contains floor shadow disc + character rig)
        sv3dPitchRot = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 6.0);
        Model3DGroup pitchGroup = new Model3DGroup {
            Transform = new RotateTransform3D(sv3dPitchRot)
        };

        // Subtle dark circular studio floor shadow disc under feet
        pitchGroup.Children.Add(CreateFloorShadowDisc());

        // Character Yaw & Walk-Bounce Group
        sv3dBodyBounce = new TranslateTransform3D(0, 0, 0);
        sv3dYawRot = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 24.0);
        Transform3DGroup charTransform = new Transform3DGroup();
        charTransform.Children.Add(sv3dBodyBounce);
        charTransform.Children.Add(new RotateTransform3D(sv3dYawRot));

        sv3dCharacterYawGroup = new Model3DGroup { Transform = charTransform };
        sv3dOpaqueGroup = new Model3DGroup();
        sv3dOverlayGroup = new Model3DGroup();

        sv3dCharacterYawGroup.Children.Add(sv3dOpaqueGroup);
        if (sv3dShowSecondLayer) {
            sv3dCharacterYawGroup.Children.Add(sv3dOverlayGroup);
        }

        pitchGroup.Children.Add(sv3dCharacterYawGroup);
        sceneGroup.Children.Add(pitchGroup);
        sv3dViewport.Children.Add(new ModelVisual3D { Content = sceneGroup });
        viewportHost.Children.Add(sv3dViewport);

        // Smooth 360° Drag Rotation (Horizontal Yaw + Subtle Vertical Pitch) & Double-Click Reset
        viewportHost.MouseLeftButtonDown += (s, e) => {
            if (e.ClickCount >= 2) {
                sv3dFlipAnimating = false;
                if (sv3dYawRot != null) sv3dYawRot.Angle = 24.0;
                if (sv3dPitchRot != null) sv3dPitchRot.Angle = 6.0;
                sv3dTargetZoom = 6.70;
                sv3dAutoSpinPauseSec = 2.0;
                UpdateFlipButtonText(true);
                return;
            }
            sv3dIsDragging = true;
            sv3dFlipAnimating = false;
            sv3dLastDragPos = e.GetPosition(viewportHost);
            viewportHost.CaptureMouse();
        };

        viewportHost.MouseMove += (s, e) => {
            if (!sv3dIsDragging || sv3dYawRot == null || sv3dPitchRot == null) return;
            Point cur = e.GetPosition(viewportHost);
            double dx = cur.X - sv3dLastDragPos.X;
            double dy = cur.Y - sv3dLastDragPos.Y;
            sv3dLastDragPos = cur;

            sv3dYawRot.Angle = NormalizeAngle360(sv3dYawRot.Angle + dx * 0.78);
            double nextPitch = sv3dPitchRot.Angle + dy * 0.42;
            if (nextPitch < -22.0) nextPitch = -22.0;
            if (nextPitch > 34.0) nextPitch = 34.0;
            sv3dPitchRot.Angle = nextPitch;
            UpdateFlipButtonText(false);
        };

        viewportHost.MouseLeftButtonUp += (s, e) => {
            if (!sv3dIsDragging) return;
            sv3dIsDragging = false;
            viewportHost.ReleaseMouseCapture();
            sv3dAutoSpinPauseSec = 2.4;
        };

        viewportHost.LostMouseCapture += (s, e) => {
            sv3dIsDragging = false;
        };

        // Mouse-Wheel Smooth Zoom
        stage.PreviewMouseWheel += (s, e) => {
            double step = (e.Delta > 0) ? -0.50 : 0.50;
            sv3dTargetZoom = Math.Max(3.90, Math.Min(9.80, sv3dTargetZoom + step));
            e.Handled = true;
        };

        stageGrid.Children.Add(viewportHost);

        // Top-Left Clean Interaction Hint
        TextBlock lblHint = new TextBlock {
            Text = "360° Sürükle • Tekerlek: Yakınlaştır",
            FontSize = 10.2,
            Foreground = BrushFrom("#7688B2"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(12, 9, 0, 0),
            IsHitTestVisible = false
        };
        stageGrid.Children.Add(lblHint);

        // Top-Right Crisp Model Pill Badge
        Border badge = new Border {
            Background = BrushFrom("#A80E162B"),
            BorderBrush = BrushFrom("#324578"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 3, 8, 3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 8, 10, 0),
            IsHitTestVisible = false
        };
        sv3dModelBadgeText = new TextBlock {
            Text = (skinModel == "slim") ? "HD 3D • Slim" : "HD 3D • Klasik",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = AccentCyan
        };
        badge.Child = sv3dModelBadgeText;
        stageGrid.Children.Add(badge);

        // Bottom Floating Translucent Glass Control Dock
        Border dock = new Border {
            Background = BrushFrom("#CC0D1326"),
            BorderBrush = BrushFrom("#304372"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(5, 4, 5, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8, 0, 8, 9)
        };

        StackPanel dockButtons = new StackPanel { Orientation = Orientation.Horizontal };

        sv3dBtnWalk = MakeStagePillButton("Yürü", true);
        sv3dBtnWalk.ToolTip = "Yürüme animasyonunu aç / durdur";
        sv3dBtnWalk.Margin = new Thickness(0, 0, 5, 0);
        sv3dBtnWalk.Click += (s, e) => {
            sv3dIsWalking = !sv3dIsWalking;
            StyleStagePillButton(sv3dBtnWalk, sv3dIsWalking ? "Yürü" : "Dur", sv3dIsWalking);
        };

        sv3dBtnLayer = MakeStagePillButton("2. Katman", true);
        sv3dBtnLayer.ToolTip = "Şapka, ceket, kol ve pantolon 2. katmanını aç / kapat";
        sv3dBtnLayer.Margin = new Thickness(0, 0, 5, 0);
        sv3dBtnLayer.Click += (s, e) => {
            sv3dShowSecondLayer = !sv3dShowSecondLayer;
            StyleStagePillButton(sv3dBtnLayer, "2. Katman", sv3dShowSecondLayer);
            ApplySecondLayerVisibility();
        };

        sv3dBtnFlip = MakeStagePillButton("Pelerini Gör", false);
        sv3dBtnFlip.Background = BrushFrom("#1E2850");
        sv3dBtnFlip.BorderBrush = BrushFrom("#4A63A8");
        sv3dBtnFlip.Foreground = AccentCyan;
        sv3dBtnFlip.ToolTip = "Pelerini Gör / Önü Gör (180° yumuşak dönüş)";
        sv3dBtnFlip.Click += (s, e) => TriggerSmoothFlip3D();

        dockButtons.Children.Add(sv3dBtnWalk);
        dockButtons.Children.Add(sv3dBtnLayer);
        dockButtons.Children.Add(sv3dBtnFlip);
        dock.Child = dockButtons;
        stageGrid.Children.Add(dock);

        stage.Child = stageGrid;

        // Build initial crisp character meshes & textures
        RefreshCrisp3DSkinTextures();
        UpdateFlipButtonText(true);

        // Start smooth frame-rate-independent animation timer
        Start3DSkinTimer();
        return stage;
    }

    private void RefreshCrisp3DSkinTextures() {
        if (sv3dOpaqueGroup == null || sv3dOverlayGroup == null) return;

        sv3dOpaqueGroup.Children.Clear();
        sv3dOverlayGroup.Children.Clear();

        string skinPath = Path.Combine(gameDir, @"skins\PROAAE.png");
        CrispTextureAsset skinAsset = LoadCrispSkinAsset(skinPath, 16);
        if (skinAsset == null) {
            skinAsset = CreateFallbackSkinAsset(16);
        }

        string capePath = ResolveCapeTexturePath();
        CrispTextureAsset capeAsset = LoadCrispCapeAsset(capePath, 16);

        bool isSlim = (skinModel == "slim");
        bool isModern64 = (skinAsset != null && skinAsset.LogicalHeight >= 64);

        if (sv3dModelBadgeText != null) {
            sv3dModelBadgeText.Text = isSlim ? "HD 3D • Slim" : "HD 3D • Klasik";
        }

        double u = Sv3dUnit;
        int armPxW = isSlim ? 3 : 4;
        double armW = armPxW * u;
        double armX = 4.0 * u + armW * 0.5 + 0.10 * u; // Tiny natural clearance so sleeve never Z-fights jacket
        double legX = 2.04 * u;

        // Shared animated transforms (keeps inner base & outer 2nd layer locked together!)
        sv3dHeadYawRot = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
        sv3dHeadPitchRot = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        Transform3DGroup headXform = new Transform3DGroup();
        headXform.Children.Add(new RotateTransform3D(sv3dHeadPitchRot, new Point3D(0, 8 * u, 0)));
        headXform.Children.Add(new RotateTransform3D(sv3dHeadYawRot, new Point3D(0, 8 * u, 0)));

        sv3dRightArmSwingRot = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        sv3dRightArmOutRot = new AxisAngleRotation3D(new Vector3D(0, 0, 1), -3.0);
        Transform3DGroup rightArmXform = new Transform3DGroup();
        rightArmXform.Children.Add(new RotateTransform3D(sv3dRightArmOutRot, new Point3D(-armX, 7.0 * u, 0)));
        rightArmXform.Children.Add(new RotateTransform3D(sv3dRightArmSwingRot, new Point3D(-armX, 6.0 * u, 0)));

        sv3dLeftArmSwingRot = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        sv3dLeftArmOutRot = new AxisAngleRotation3D(new Vector3D(0, 0, 1), 3.0);
        Transform3DGroup leftArmXform = new Transform3DGroup();
        leftArmXform.Children.Add(new RotateTransform3D(sv3dLeftArmOutRot, new Point3D(armX, 7.0 * u, 0)));
        leftArmXform.Children.Add(new RotateTransform3D(sv3dLeftArmSwingRot, new Point3D(armX, 6.0 * u, 0)));

        sv3dRightLegSwingRot = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        RotateTransform3D rightLegXform = new RotateTransform3D(sv3dRightLegSwingRot, new Point3D(-legX, -4.0 * u, 0));

        sv3dLeftLegSwingRot = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        RotateTransform3D leftLegXform = new RotateTransform3D(sv3dLeftLegSwingRot, new Point3D(legX, -4.0 * u, 0));

        // ---------------------------------------------------------------------
        // 1. OPAQUE BASE SKIN LAYER (Rendered FIRST -> clean depth buffer)
        // ---------------------------------------------------------------------
        // Head (8x8x8, UV origin 0,0)
        Model3DGroup headBase = new Model3DGroup { Transform = headXform };
        AddMinecraftCuboid(headBase, skinAsset, 0, 12 * u, 0, 8 * u, 8 * u, 8 * u, 0, 0, 8, 8, 8, false, false);
        sv3dOpaqueGroup.Children.Add(headBase);

        // Torso (8x12x4, UV origin 16,16)
        Model3DGroup torsoBase = new Model3DGroup();
        AddMinecraftCuboid(torsoBase, skinAsset, 0, 2 * u, 0, 8 * u, 12 * u, 4 * u, 16, 16, 8, 12, 4, false, false);
        sv3dOpaqueGroup.Children.Add(torsoBase);

        // Right Arm (3 or 4 x 12 x 4, UV origin 40,16)
        Model3DGroup rArmBase = new Model3DGroup { Transform = rightArmXform };
        AddMinecraftCuboid(rArmBase, skinAsset, -armX, 2 * u, 0, armW, 12 * u, 4 * u, 40, 16, armPxW, 12, 4, false, false);
        sv3dOpaqueGroup.Children.Add(rArmBase);

        // Left Arm (Modern 64x64: UV origin 32,48; Legacy 64x32: mirrored 40,16)
        Model3DGroup lArmBase = new Model3DGroup { Transform = leftArmXform };
        AddMinecraftCuboid(
            lArmBase, skinAsset, armX, 2 * u, 0, armW, 12 * u, 4 * u,
            isModern64 ? 32 : 40, isModern64 ? 48 : 16, armPxW, 12, 4, false, !isModern64
        );
        sv3dOpaqueGroup.Children.Add(lArmBase);

        // Right Leg (4x12x4, UV origin 0,16)
        Model3DGroup rLegBase = new Model3DGroup { Transform = rightLegXform };
        AddMinecraftCuboid(rLegBase, skinAsset, -legX, -10 * u, 0, 4 * u, 12 * u, 4 * u, 0, 16, 4, 12, 4, false, false);
        sv3dOpaqueGroup.Children.Add(rLegBase);

        // Left Leg (Modern 64x64: UV origin 16,48; Legacy 64x32: mirrored 0,16)
        Model3DGroup lLegBase = new Model3DGroup { Transform = leftLegXform };
        AddMinecraftCuboid(
            lLegBase, skinAsset, legX, -10 * u, 0, 4 * u, 12 * u, 4 * u,
            isModern64 ? 16 : 0, isModern64 ? 48 : 16, 4, 12, 4, false, !isModern64
        );
        sv3dOpaqueGroup.Children.Add(lLegBase);

        // ---------------------------------------------------------------------
        // 2. CRISP UPSCALED AAE CAPE (10x16x1 behind torso with breathing sway)
        // ---------------------------------------------------------------------
        sv3dCapeTiltRot = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 13.0);
        if (capeAsset != null) {
            Model3DGroup capeGroup = new Model3DGroup();
            AddCapeBox(capeGroup, capeAsset, 0, 0, -2.90 * u, 10 * u, 16 * u, 1.0 * u);
            capeGroup.Transform = new RotateTransform3D(sv3dCapeTiltRot, new Point3D(0, 8.0 * u, -2.35 * u));
            sv3dOpaqueGroup.Children.Add(capeGroup);
        }

        // ---------------------------------------------------------------------
        // 3. OUTER 2ND-LAYER OVERLAYS (Rendered SECOND, non-transparent quads only!)
        // ---------------------------------------------------------------------
        // Hat (9x9x9, +0.5px inflation per side, UV origin 32,0 — present on 64x32 AND 64x64)
        Model3DGroup hatOverlay = new Model3DGroup { Transform = headXform };
        AddMinecraftCuboid(hatOverlay, skinAsset, 0, 12 * u, 0, 9.0 * u, 9.0 * u, 9.0 * u, 32, 0, 8, 8, 8, true, false);
        if (hatOverlay.Children.Count > 0) sv3dOverlayGroup.Children.Add(hatOverlay);

        if (isModern64) {
            // Jacket (8.5x12.5x4.5, +0.25px inflation, UV origin 16,32)
            Model3DGroup jacketOverlay = new Model3DGroup();
            AddMinecraftCuboid(jacketOverlay, skinAsset, 0, 2 * u, 0, 8.5 * u, 12.5 * u, 4.5 * u, 16, 32, 8, 12, 4, true, false);
            if (jacketOverlay.Children.Count > 0) sv3dOverlayGroup.Children.Add(jacketOverlay);

            // Right Sleeve (armW+0.5 x 12.5 x 4.5, UV origin 40,32)
            Model3DGroup rSleeveOverlay = new Model3DGroup { Transform = rightArmXform };
            AddMinecraftCuboid(rSleeveOverlay, skinAsset, -armX, 2 * u, 0, (armPxW + 0.5) * u, 12.5 * u, 4.5 * u, 40, 32, armPxW, 12, 4, true, false);
            if (rSleeveOverlay.Children.Count > 0) sv3dOverlayGroup.Children.Add(rSleeveOverlay);

            // Left Sleeve (armW+0.5 x 12.5 x 4.5, UV origin 48,48)
            Model3DGroup lSleeveOverlay = new Model3DGroup { Transform = leftArmXform };
            AddMinecraftCuboid(lSleeveOverlay, skinAsset, armX, 2 * u, 0, (armPxW + 0.5) * u, 12.5 * u, 4.5 * u, 48, 48, armPxW, 12, 4, true, false);
            if (lSleeveOverlay.Children.Count > 0) sv3dOverlayGroup.Children.Add(lSleeveOverlay);

            // Right Pants (4.5x12.5x4.5, UV origin 0,32)
            Model3DGroup rPantsOverlay = new Model3DGroup { Transform = rightLegXform };
            AddMinecraftCuboid(rPantsOverlay, skinAsset, -legX, -10 * u, 0, 4.5 * u, 12.5 * u, 4.5 * u, 0, 32, 4, 12, 4, true, false);
            if (rPantsOverlay.Children.Count > 0) sv3dOverlayGroup.Children.Add(rPantsOverlay);

            // Left Pants (4.5x12.5x4.5, UV origin 0,48)
            Model3DGroup lPantsOverlay = new Model3DGroup { Transform = leftLegXform };
            AddMinecraftCuboid(lPantsOverlay, skinAsset, legX, -10 * u, 0, 4.5 * u, 12.5 * u, 4.5 * u, 0, 48, 4, 12, 4, true, false);
            if (lPantsOverlay.Children.Count > 0) sv3dOverlayGroup.Children.Add(lPantsOverlay);
        }

        ApplySecondLayerVisibility();
        ApplyPoseAngles();
    }

    private void Stop3DSkinTimer() {
        if (sv3dTimer != null) {
            sv3dTimer.Stop();
        }
        if (sv3dClock != null) {
            sv3dClock.Stop();
        }
    }

    // =========================================================================
    // 16X NEAREST-NEIGHBOR CRISP PIXEL TEXTURE LOADER
    // =========================================================================
    private static BitmapSource LoadCrispPixelTexture(string path, int scale = 16) {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try {
            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream inMs = new MemoryStream(raw))
            using (System.Drawing.Bitmap src = new System.Drawing.Bitmap(inMs)) {
                return UpscaleBitmapNearest(src, scale);
            }
        } catch {
            return null;
        }
    }

    private static BitmapSource UpscaleBitmapNearest(System.Drawing.Bitmap src, int scale) {
        if (src == null || src.Width <= 0 || src.Height <= 0) return null;
        int effScale = scale < 1 ? 1 : scale;
        while (effScale > 1 && (src.Width * effScale > 2048 || src.Height * effScale > 2048)) {
            effScale = Math.Max(1, effScale / 2);
        }

        int dw = src.Width * effScale;
        int dh = src.Height * effScale;

        using (System.Drawing.Bitmap dst = new System.Drawing.Bitmap(dw, dh, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(dst)) {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighSpeed;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
                g.DrawImage(src, new System.Drawing.Rectangle(0, 0, dw, dh), 0, 0, src.Width, src.Height, System.Drawing.GraphicsUnit.Pixel);
            }

            using (MemoryStream pngMs = new MemoryStream()) {
                dst.Save(pngMs, System.Drawing.Imaging.ImageFormat.Png);
                pngMs.Position = 0;
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = pngMs;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
        }
    }

    private static CrispTextureAsset LoadCrispSkinAsset(string path, int scale) {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try {
            BitmapSource upscaled = LoadCrispPixelTexture(path, scale);
            if (upscaled == null) return null;

            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream inMs = new MemoryStream(raw))
            using (System.Drawing.Bitmap src = new System.Drawing.Bitmap(inMs)) {
                int w = src.Width;
                int h = src.Height;
                if (w < 16 || h < 16) return null;
                return new CrispTextureAsset {
                    Upscaled = upscaled,
                    OrigWidth = w,
                    OrigHeight = h,
                    LogicalWidth = 64,
                    LogicalHeight = (h * 2 == w) ? 32 : 64,
                    AlphaPixels = ExtractAlphaChannel(src)
                };
            }
        } catch {
            return null;
        }
    }

    private static CrispTextureAsset LoadCrispCapeAsset(string path, int scale) {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try {
            BitmapSource upscaled = LoadCrispPixelTexture(path, scale);
            if (upscaled == null) return null;

            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream inMs = new MemoryStream(raw))
            using (System.Drawing.Bitmap src = new System.Drawing.Bitmap(inMs)) {
                int w = src.Width;
                int h = src.Height;
                if (w < 16 || h < 16) return null;
                bool isStandard64x32 = (w >= h * 1.8);
                return new CrispTextureAsset {
                    Upscaled = upscaled,
                    OrigWidth = w,
                    OrigHeight = h,
                    LogicalWidth = isStandard64x32 ? 64 : 22,
                    LogicalHeight = isStandard64x32 ? 32 : 17,
                    AlphaPixels = null
                };
            }
        } catch {
            return null;
        }
    }

    private static byte[] ExtractAlphaChannel(System.Drawing.Bitmap src) {
        int w = src.Width;
        int h = src.Height;
        byte[] alpha = new byte[w * h];
        System.Drawing.Imaging.BitmapData bd = null;
        try {
            bd = src.LockBits(
                new System.Drawing.Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb
            );
            int stride = Math.Abs(bd.Stride);
            byte[] rowBuf = new byte[stride];
            for (int y = 0; y < h; y++) {
                IntPtr rowPtr = new IntPtr(bd.Scan0.ToInt64() + (long)y * bd.Stride);
                System.Runtime.InteropServices.Marshal.Copy(rowPtr, rowBuf, 0, stride);
                int rowOffset = y * w;
                for (int x = 0; x < w; x++) {
                    alpha[rowOffset + x] = rowBuf[x * 4 + 3]; // BGRA layout -> index 3 is Alpha
                }
            }
        } catch {
            for (int y = 0; y < h; y++) {
                for (int x = 0; x < w; x++) {
                    alpha[y * w + x] = src.GetPixel(x, y).A;
                }
            }
        } finally {
            if (bd != null) {
                try { src.UnlockBits(bd); } catch { }
            }
        }
        return alpha;
    }

    private string ResolveCapeTexturePath() {
        string primary = Path.Combine(gameDir, @"capes\AAE_Cape.png");
        if (File.Exists(primary)) return primary;
        string fallback1 = Path.Combine(baseDir, @"cosmetics\capes\AAE_Cape.png");
        if (File.Exists(fallback1)) return fallback1;
        string fallback2 = Path.Combine(baseDir, "AAE_Cape.png");
        if (File.Exists(fallback2)) return fallback2;
        return null;
    }

    // Built-in crisp pixel-art fallback skin if no local PNG exists yet
    private static CrispTextureAsset CreateFallbackSkinAsset(int scale) {
        using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(64, 64, System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp)) {
                g.Clear(System.Drawing.Color.Transparent);
                // Head base (skin tone + hair + eyes)
                FillRect(g, 0, 0, 32, 16, 224, 178, 142);
                FillRect(g, 8, 0, 8, 8, 56, 38, 28);
                FillRect(g, 0, 8, 8, 3, 56, 38, 28);
                FillRect(g, 16, 8, 8, 3, 56, 38, 28);
                FillRect(g, 24, 8, 8, 6, 56, 38, 28);
                FillRect(g, 8, 8, 8, 2, 56, 38, 28);
                FillRect(g, 9, 11, 2, 1, 255, 255, 255);
                FillRect(g, 10, 11, 1, 1, 45, 76, 165);
                FillRect(g, 13, 11, 2, 1, 255, 255, 255);
                FillRect(g, 13, 11, 1, 1, 45, 76, 165);
                FillRect(g, 11, 13, 2, 1, 178, 120, 96);
                // Torso (AAE cyan/indigo jersey)
                FillRect(g, 16, 16, 24, 16, 18, 148, 172);
                FillRect(g, 22, 22, 4, 4, 245, 196, 81);
                // Arms
                FillRect(g, 40, 16, 16, 16, 224, 178, 142);
                FillRect(g, 40, 16, 16, 8, 18, 148, 172);
                FillRect(g, 32, 48, 16, 16, 224, 178, 142);
                FillRect(g, 32, 48, 16, 8, 18, 148, 172);
                // Legs (indigo jeans + dark boots)
                FillRect(g, 0, 16, 16, 16, 48, 62, 128);
                FillRect(g, 0, 29, 16, 3, 46, 50, 66);
                FillRect(g, 16, 48, 16, 16, 48, 62, 128);
                FillRect(g, 16, 61, 16, 3, 46, 50, 66);
            }
            return new CrispTextureAsset {
                Upscaled = UpscaleBitmapNearest(bmp, scale),
                OrigWidth = 64,
                OrigHeight = 64,
                LogicalWidth = 64,
                LogicalHeight = 64,
                AlphaPixels = ExtractAlphaChannel(bmp)
            };
        }
    }

    private static void FillRect(System.Drawing.Graphics g, int x, int y, int w, int h, int r, int gr, int b) {
        using (System.Drawing.SolidBrush br = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, r, gr, b))) {
            g.FillRectangle(br, x, y, w, h);
        }
    }

    // =========================================================================
    // CRISP VOXEL MESH & EXACT MINECRAFT UV BUILDER
    // =========================================================================
    private static void AddMinecraftCuboid(
        Model3DGroup group, CrispTextureAsset tex,
        double cx, double cy, double cz,
        double sx, double sy, double sz,
        int ox, int oy, int pw, int ph, int pd,
        bool isOverlay, bool mirrorHorizontal) {

        double x0 = cx - sx * 0.5, x1 = cx + sx * 0.5;
        double y0 = cy - sy * 0.5, y1 = cy + sy * 0.5;
        double z0 = cz - sz * 0.5, z1 = cz + sz * 0.5;

        // Standard Minecraft cuboid UV layout:
        //   Top:    (ox + pd, oy, pw, pd)
        //   Bottom: (ox + pd + pw, oy, pw, pd)
        //   Right:  (ox, oy + pd, pd, ph)
        //   Front:  (ox + pd, oy + pd, pw, ph)
        //   Left:   (ox + pd + pw, oy + pd, pd, ph)
        //   Back:   (ox + pd + pw + pd, oy + pd, pw, ph)
        int rightX = mirrorHorizontal ? (ox + pd + pw) : ox;
        int leftX = mirrorHorizontal ? ox : (ox + pd + pw);

        // Front (+Z)
        AddTexturedFace(group, tex,
            new Point3D(x0, y0, z1), new Point3D(x1, y0, z1),
            new Point3D(x1, y1, z1), new Point3D(x0, y1, z1),
            ox + pd, oy + pd, pw, ph, isOverlay, mirrorHorizontal, false);

        // Back (-Z)
        AddTexturedFace(group, tex,
            new Point3D(x1, y0, z0), new Point3D(x0, y0, z0),
            new Point3D(x0, y1, z0), new Point3D(x1, y1, z0),
            ox + pd + pw + pd, oy + pd, pw, ph, isOverlay, mirrorHorizontal, false);

        // Right (-X)
        AddTexturedFace(group, tex,
            new Point3D(x0, y0, z0), new Point3D(x0, y0, z1),
            new Point3D(x0, y1, z1), new Point3D(x0, y1, z0),
            rightX, oy + pd, pd, ph, isOverlay, mirrorHorizontal, false);

        // Left (+X)
        AddTexturedFace(group, tex,
            new Point3D(x1, y0, z1), new Point3D(x1, y0, z0),
            new Point3D(x1, y1, z0), new Point3D(x1, y1, z1),
            leftX, oy + pd, pd, ph, isOverlay, mirrorHorizontal, false);

        // Top (+Y)
        AddTexturedFace(group, tex,
            new Point3D(x0, y1, z1), new Point3D(x1, y1, z1),
            new Point3D(x1, y1, z0), new Point3D(x0, y1, z0),
            ox + pd, oy, pw, pd, isOverlay, mirrorHorizontal, false);

        // Bottom (-Y): Minecraft skin UV maps v=0 to back (-Z) and v=1 to front (+Z)
        AddTexturedFace(group, tex,
            new Point3D(x0, y0, z1), new Point3D(x1, y0, z1),
            new Point3D(x1, y0, z0), new Point3D(x0, y0, z0),
            ox + pd + pw, oy, pw, pd, isOverlay, mirrorHorizontal, true);
    }

    // Minecraft Cape (10x16x1):
    //   Outer visible back (-Z): 1..11, 1..17 -> (1, 1, 10, 16)
    //   Inner lining (+Z):      12..22, 1..17 -> (12, 1, 10, 16)
    //   1px edges: left/right (0,1,1,16) & (11,1,1,16), top (1,0,10,1), bottom (11,0,10,1)
    private static void AddCapeBox(
        Model3DGroup group, CrispTextureAsset cape,
        double cx, double cy, double cz, double sx, double sy, double sz) {

        double x0 = cx - sx * 0.5, x1 = cx + sx * 0.5;
        double y0 = cy - sy * 0.5, y1 = cy + sy * 0.5;
        double z0 = cz - sz * 0.5, z1 = cz + sz * 0.5;

        // Inner face (+Z, facing player's back) -> 12..22, 1..17
        AddTexturedFace(group, cape,
            new Point3D(x0, y0, z1), new Point3D(x1, y0, z1),
            new Point3D(x1, y1, z1), new Point3D(x0, y1, z1),
            12, 1, 10, 16, false, false, false);

        // Outer face (-Z, main AAE cape emblem visible from behind!) -> 1..11, 1..17
        AddTexturedFace(group, cape,
            new Point3D(x1, y0, z0), new Point3D(x0, y0, z0),
            new Point3D(x0, y1, z0), new Point3D(x1, y1, z0),
            1, 1, 10, 16, false, false, false);

        // Right 1px edge (-X)
        AddTexturedFace(group, cape,
            new Point3D(x0, y0, z0), new Point3D(x0, y0, z1),
            new Point3D(x0, y1, z1), new Point3D(x0, y1, z0),
            11, 1, 1, 16, false, false, false);

        // Left 1px edge (+X)
        AddTexturedFace(group, cape,
            new Point3D(x1, y0, z1), new Point3D(x1, y0, z0),
            new Point3D(x1, y1, z0), new Point3D(x1, y1, z1),
            0, 1, 1, 16, false, false, false);

        // Top 1px edge (+Y)
        AddTexturedFace(group, cape,
            new Point3D(x0, y1, z1), new Point3D(x1, y1, z1),
            new Point3D(x1, y1, z0), new Point3D(x0, y1, z0),
            1, 0, 10, 1, false, false, false);

        // Bottom 1px edge (-Y)
        AddTexturedFace(group, cape,
            new Point3D(x0, y0, z1), new Point3D(x1, y0, z1),
            new Point3D(x1, y0, z0), new Point3D(x0, y0, z0),
            11, 0, 10, 1, false, false, true);
    }

    private static void AddTexturedFace(
        Model3DGroup group, CrispTextureAsset tex,
        Point3D pBL, Point3D pBR, Point3D pTR, Point3D pTL,
        int lx, int ly, int lw, int lh,
        bool isOverlay, bool mirrorU, bool flipWinding) {

        if (tex == null || tex.Upscaled == null) return;

        // For 2nd-layer overlays, skip 100% transparent faces and emit greedy opaque pixel runs
        // so transparent overlay pixels NEVER create Z-buffer occlusion artifacts!
        if (isOverlay && tex.AlphaPixels != null) {
            AddCrispOverlayFace(group, tex, pBL, pBR, pTR, pTL, lx, ly, lw, lh, mirrorU, flipWinding);
            return;
        }

        int cropW, cropH;
        Material mat = CreateCrispFaceMaterial(tex, lx, ly, lw, lh, out cropW, out cropH);
        if (mat == null) return;

        double epsU = 0.5 / Math.Max(1, cropW);
        double epsV = 0.5 / Math.Max(1, cropH);
        double uLeft = mirrorU ? (1.0 - epsU) : epsU;
        double uRight = mirrorU ? epsU : (1.0 - epsU);
        double vTop = epsV;
        double vBot = 1.0 - epsV;

        MeshGeometry3D mesh = new MeshGeometry3D();
        mesh.Positions.Add(pBL);
        mesh.Positions.Add(pBR);
        mesh.Positions.Add(pTR);
        mesh.Positions.Add(pTL);
        mesh.TextureCoordinates.Add(new Point(uLeft, vBot));
        mesh.TextureCoordinates.Add(new Point(uRight, vBot));
        mesh.TextureCoordinates.Add(new Point(uRight, vTop));
        mesh.TextureCoordinates.Add(new Point(uLeft, vTop));
        if (flipWinding) {
            mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(1);
            mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(3); mesh.TriangleIndices.Add(2);
        } else {
            mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(1); mesh.TriangleIndices.Add(2);
            mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(3);
        }
        mesh.Freeze();

        GeometryModel3D model = new GeometryModel3D(mesh, mat);
        model.Freeze();
        group.Children.Add(model);
    }

    private static void AddCrispOverlayFace(
        Model3DGroup group, CrispTextureAsset tex,
        Point3D pBL, Point3D pBR, Point3D pTR, Point3D pTL,
        int lx, int ly, int lw, int lh, bool mirrorU, bool flipWinding) {

        double oxScale = (double)tex.OrigWidth / tex.LogicalWidth;
        double oyScale = (double)tex.OrigHeight / tex.LogicalHeight;
        int ox0 = Math.Max(0, Math.Min(tex.OrigWidth - 1, (int)Math.Round(lx * oxScale)));
        int oy0 = Math.Max(0, Math.Min(tex.OrigHeight - 1, (int)Math.Round(ly * oyScale)));
        int ow = Math.Max(1, Math.Min(tex.OrigWidth - ox0, (int)Math.Round(lw * oxScale)));
        int oh = Math.Max(1, Math.Min(tex.OrigHeight - oy0, (int)Math.Round(lh * oyScale)));

        // Use exact original pixel mask up to 24x24 (exact 1:1 on 64x64 and 128x128 skins!)
        int maskW = (ow <= 24 && oh <= 24) ? ow : lw;
        int maskH = (ow <= 24 && oh <= 24) ? oh : lh;
        bool[,] solid = new bool[maskW, maskH];
        int solidCount = 0;

        for (int r = 0; r < maskH; r++) {
            int sy0 = oy0 + (r * oh) / maskH;
            int sy1 = Math.Max(sy0 + 1, oy0 + ((r + 1) * oh) / maskH);
            if (sy1 > tex.OrigHeight) sy1 = tex.OrigHeight;
            for (int c = 0; c < maskW; c++) {
                int sx0 = ox0 + (c * ow) / maskW;
                int sx1 = Math.Max(sx0 + 1, ox0 + ((c + 1) * ow) / maskW);
                if (sx1 > tex.OrigWidth) sx1 = tex.OrigWidth;

                bool hasPixel = false;
                for (int y = sy0; y < sy1 && !hasPixel; y++) {
                    int rowBase = y * tex.OrigWidth;
                    for (int x = sx0; x < sx1; x++) {
                        if (tex.AlphaPixels[rowBase + x] > 10) {
                            hasPixel = true;
                            break;
                        }
                    }
                }
                if (hasPixel) {
                    solid[c, r] = true;
                    solidCount++;
                }
            }
        }

        // Completely transparent 2nd-layer face -> emit zero triangles!
        if (solidCount == 0) return;

        int cropW, cropH;
        Material mat = CreateCrispFaceMaterial(tex, lx, ly, lw, lh, out cropW, out cropH);
        if (mat == null) return;

        double epsU = 0.5 / Math.Max(1, cropW);
        double epsV = 0.5 / Math.Max(1, cropH);

        Vector3D rightVec = pTR - pTL;
        Vector3D downVec = pBL - pTL;

        MeshGeometry3D mesh = new MeshGeometry3D();
        bool[,] visited = new bool[maskW, maskH];

        for (int r = 0; r < maskH; r++) {
            for (int c = 0; c < maskW; c++) {
                if (!solid[c, r] || visited[c, r]) continue;

                // Greedy 2D rectangle expansion over contiguous non-transparent pixels
                int cEnd = c + 1;
                while (cEnd < maskW && solid[cEnd, r] && !visited[cEnd, r]) cEnd++;

                int rEnd = r + 1;
                while (rEnd < maskH) {
                    bool rowMatch = true;
                    for (int x = c; x < cEnd; x++) {
                        if (!solid[x, rEnd] || visited[x, rEnd]) {
                            rowMatch = false;
                            break;
                        }
                    }
                    if (!rowMatch) break;
                    rEnd++;
                }

                for (int yy = r; yy < rEnd; yy++) {
                    for (int xx = c; xx < cEnd; xx++) {
                        visited[xx, yy] = true;
                    }
                }

                double u0 = (double)c / maskW;
                double u1 = (double)cEnd / maskW;
                double v0 = (double)r / maskH;
                double v1 = (double)rEnd / maskH;

                double posU0 = mirrorU ? (1.0 - u1) : u0;
                double posU1 = mirrorU ? (1.0 - u0) : u1;

                Point3D qTL = pTL + rightVec * posU0 + downVec * v0;
                Point3D qTR = pTL + rightVec * posU1 + downVec * v0;
                Point3D qBR = pTL + rightVec * posU1 + downVec * v1;
                Point3D qBL = pTL + rightVec * posU0 + downVec * v1;

                double tu0 = u0 + epsU;
                double tu1 = u1 - epsU;
                if (tu0 > tu1) { double m = (u0 + u1) * 0.5; tu0 = m; tu1 = m; }
                double tv0 = v0 + epsV;
                double tv1 = v1 - epsV;
                if (tv0 > tv1) { double m = (v0 + v1) * 0.5; tv0 = m; tv1 = m; }

                double uvLeft = mirrorU ? tu1 : tu0;
                double uvRight = mirrorU ? tu0 : tu1;

                int idx = mesh.Positions.Count;
                mesh.Positions.Add(qBL);
                mesh.Positions.Add(qBR);
                mesh.Positions.Add(qTR);
                mesh.Positions.Add(qTL);

                mesh.TextureCoordinates.Add(new Point(uvLeft, tv1));
                mesh.TextureCoordinates.Add(new Point(uvRight, tv1));
                mesh.TextureCoordinates.Add(new Point(uvRight, tv0));
                mesh.TextureCoordinates.Add(new Point(uvLeft, tv0));

                if (flipWinding) {
                    mesh.TriangleIndices.Add(idx);
                    mesh.TriangleIndices.Add(idx + 2);
                    mesh.TriangleIndices.Add(idx + 1);
                    mesh.TriangleIndices.Add(idx);
                    mesh.TriangleIndices.Add(idx + 3);
                    mesh.TriangleIndices.Add(idx + 2);
                } else {
                    mesh.TriangleIndices.Add(idx);
                    mesh.TriangleIndices.Add(idx + 1);
                    mesh.TriangleIndices.Add(idx + 2);
                    mesh.TriangleIndices.Add(idx);
                    mesh.TriangleIndices.Add(idx + 2);
                    mesh.TriangleIndices.Add(idx + 3);
                }
            }
        }

        if (mesh.Positions.Count == 0) return;
        mesh.Freeze();

        GeometryModel3D model = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        model.Freeze();
        group.Children.Add(model);
    }

    private static Material CreateCrispFaceMaterial(
        CrispTextureAsset tex, int lx, int ly, int lw, int lh,
        out int cropW, out int cropH) {

        cropW = 1;
        cropH = 1;
        if (tex == null || tex.Upscaled == null) return null;

        try {
            double sx = (double)tex.Upscaled.PixelWidth / tex.LogicalWidth;
            double sy = (double)tex.Upscaled.PixelHeight / tex.LogicalHeight;

            int x = Math.Max(0, Math.Min(tex.Upscaled.PixelWidth - 1, (int)Math.Round(lx * sx)));
            int y = Math.Max(0, Math.Min(tex.Upscaled.PixelHeight - 1, (int)Math.Round(ly * sy)));
            int w = Math.Max(1, Math.Min(tex.Upscaled.PixelWidth - x, (int)Math.Round(lw * sx)));
            int h = Math.Max(1, Math.Min(tex.Upscaled.PixelHeight - y, (int)Math.Round(lh * sy)));

            cropW = w;
            cropH = h;

            CroppedBitmap crop = new CroppedBitmap(tex.Upscaled, new Int32Rect(x, y, w, h));
            crop.Freeze();

            ImageBrush brush = new ImageBrush(crop) {
                Stretch = Stretch.Fill,
                TileMode = TileMode.None,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 1, 1)
            };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.NearestNeighbor);
            brush.Freeze();

            DiffuseMaterial mat = new DiffuseMaterial(brush);
            mat.Freeze();
            return mat;
        } catch {
            return null;
        }
    }

    // Subtle soft circular studio floor shadow disc directly beneath the character
    private static GeometryModel3D CreateFloorShadowDisc() {
        double floorY = -16.45 * Sv3dUnit;
        double r = 1.18;

        MeshGeometry3D mesh = new MeshGeometry3D();
        mesh.Positions.Add(new Point3D(-r, floorY, r));
        mesh.Positions.Add(new Point3D(r, floorY, r));
        mesh.Positions.Add(new Point3D(r, floorY, -r));
        mesh.Positions.Add(new Point3D(-r, floorY, -r));
        mesh.TextureCoordinates.Add(new Point(0, 1));
        mesh.TextureCoordinates.Add(new Point(1, 1));
        mesh.TextureCoordinates.Add(new Point(1, 0));
        mesh.TextureCoordinates.Add(new Point(0, 0));
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(1); mesh.TriangleIndices.Add(2);
        mesh.TriangleIndices.Add(0); mesh.TriangleIndices.Add(2); mesh.TriangleIndices.Add(3);
        mesh.Freeze();

        RadialGradientBrush shadowBrush = new RadialGradientBrush {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(215, 2, 4, 10), 0.0));
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(148, 4, 7, 16), 0.48));
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(48, 6, 12, 26), 0.78));
        shadowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 6, 12, 26), 1.0));
        shadowBrush.Freeze();

        // Emissive shadow disc keeps consistent subtle dark tone independent of light direction
        Material mat = new EmissiveMaterial(shadowBrush);
        mat.Freeze();

        GeometryModel3D disc = new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        disc.Freeze();
        return disc;
    }

    // =========================================================================
    // ANIMATION LOOP, SMOOTH FLIP & STAGE UI HELPERS
    // =========================================================================
    private void Start3DSkinTimer() {
        Stop3DSkinTimer();
        sv3dClock = Stopwatch.StartNew();
        sv3dLastTickSec = 0.0;

        sv3dTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        sv3dTimer.Tick += On3DSkinAnimationTick;
        sv3dTimer.Start();
    }

    private void On3DSkinAnimationTick(object sender, EventArgs e) {
        if (sv3dClock == null) return;
        double now = sv3dClock.Elapsed.TotalSeconds;
        double dt = now - sv3dLastTickSec;
        sv3dLastTickSec = now;
        if (dt <= 0.0 || dt > 0.12) dt = 0.016;

        // Zero CPU burn when Wardrobe tab is hidden or launcher is minimized
        if (viewWardrobe == null || viewWardrobe.Visibility != Visibility.Visible || WindowState == WindowState.Minimized) {
            return;
        }

        // Smooth camera zoom interpolation
        if (sv3dCamera != null && Math.Abs(sv3dCurrentZoom - sv3dTargetZoom) > 0.002) {
            sv3dCurrentZoom += (sv3dTargetZoom - sv3dCurrentZoom) * Math.Min(1.0, dt * 11.0);
            sv3dCamera.Position = new Point3D(0, 0.20, sv3dCurrentZoom);
        }

        // Smooth 180° flip animation OR gentle turntable auto-spin
        if (sv3dFlipAnimating && sv3dYawRot != null) {
            sv3dFlipElapsedSec += dt;
            double t = Math.Min(1.0, sv3dFlipElapsedSec / 0.42);
            double ease = 1.0 - Math.Pow(1.0 - t, 3.0); // Cubic ease-out
            sv3dYawRot.Angle = NormalizeAngle360(sv3dFlipStartYaw + sv3dFlipDeltaYaw * ease);
            UpdateFlipButtonText(false);
            if (t >= 1.0) {
                sv3dFlipAnimating = false;
            }
        } else if (!sv3dIsDragging && sv3dYawRot != null) {
            if (sv3dAutoSpinPauseSec > 0.0) {
                sv3dAutoSpinPauseSec = Math.Max(0.0, sv3dAutoSpinPauseSec - dt);
            } else {
                sv3dYawRot.Angle = NormalizeAngle360(sv3dYawRot.Angle + dt * 22.0);
                UpdateFlipButtonText(false);
            }
        }

        // Smooth blend between Walking & Idle poses
        double targetBlend = sv3dIsWalking ? 1.0 : 0.0;
        sv3dWalkBlend += (targetBlend - sv3dWalkBlend) * Math.Min(1.0, dt * 8.0);

        sv3dIdlePhase += dt * 1.75;
        if (sv3dWalkBlend > 0.005) {
            sv3dWalkPhase += dt * 4.2;
        }

        ApplyPoseAngles();
    }

    private void ApplyPoseAngles() {
        double sinWalk = Math.Sin(sv3dWalkPhase);
        double walkFactor = sv3dWalkBlend;
        double idleBreath = Math.Sin(sv3dIdlePhase);

        double armSwing = 24.0 * sinWalk * walkFactor + 1.8 * idleBreath * (1.0 - walkFactor);
        double legSwing = 25.0 * sinWalk * walkFactor;
        double armOut = 3.2 + 1.3 * Math.Sin(sv3dIdlePhase * 0.85);

        if (sv3dRightArmSwingRot != null) sv3dRightArmSwingRot.Angle = armSwing;
        if (sv3dLeftArmSwingRot != null) sv3dLeftArmSwingRot.Angle = -armSwing;
        if (sv3dRightArmOutRot != null) sv3dRightArmOutRot.Angle = -armOut;
        if (sv3dLeftArmOutRot != null) sv3dLeftArmOutRot.Angle = armOut;

        if (sv3dRightLegSwingRot != null) sv3dRightLegSwingRot.Angle = -legSwing;
        if (sv3dLeftLegSwingRot != null) sv3dLeftLegSwingRot.Angle = legSwing;

        if (sv3dHeadYawRot != null) {
            sv3dHeadYawRot.Angle = 4.5 * Math.Sin(sv3dWalkPhase * 0.5) * walkFactor + 2.5 * Math.Sin(sv3dIdlePhase * 0.55) * (1.0 - walkFactor);
        }
        if (sv3dHeadPitchRot != null) {
            sv3dHeadPitchRot.Angle = 1.6 * Math.Sin(sv3dIdlePhase * 0.9);
        }

        if (sv3dBodyBounce != null) {
            sv3dBodyBounce.OffsetY = Math.Abs(sinWalk) * 0.032 * walkFactor;
        }

        // Natural cape tilt + gentle breathing sway (flares slightly further out while walking)
        if (sv3dCapeTiltRot != null) {
            double baseTilt = 11.5 + 5.5 * walkFactor;
            double sway = 2.4 * Math.Sin(sv3dIdlePhase * 1.1) + 4.0 * Math.Abs(sinWalk) * walkFactor;
            sv3dCapeTiltRot.Angle = baseTilt + sway;
        }
    }

    private void TriggerSmoothFlip3D() {
        if (sv3dYawRot == null) return;
        double cur = NormalizeAngle360(sv3dYawRot.Angle);
        bool currentlyBack = IsBackFacing(cur);
        double target = currentlyBack ? 24.0 : 196.0;
        double delta = ((target - cur + 540.0) % 360.0) - 180.0;

        sv3dFlipStartYaw = cur;
        sv3dFlipDeltaYaw = delta;
        sv3dFlipElapsedSec = 0.0;
        sv3dFlipAnimating = true;
        sv3dAutoSpinPauseSec = 4.0;
    }

    private void ApplySecondLayerVisibility() {
        if (sv3dCharacterYawGroup == null || sv3dOverlayGroup == null) return;
        bool attached = sv3dCharacterYawGroup.Children.Contains(sv3dOverlayGroup);
        if (sv3dShowSecondLayer && !attached) {
            sv3dCharacterYawGroup.Children.Add(sv3dOverlayGroup);
        } else if (!sv3dShowSecondLayer && attached) {
            sv3dCharacterYawGroup.Children.Remove(sv3dOverlayGroup);
        }
    }

    private void UpdateFlipButtonText(bool force) {
        if (sv3dBtnFlip == null || sv3dYawRot == null) return;
        bool back = IsBackFacing(NormalizeAngle360(sv3dYawRot.Angle));
        if (force || back != sv3dLastShowingBack) {
            sv3dLastShowingBack = back;
            sv3dBtnFlip.Content = back ? "Önü Gör" : "Pelerini Gör";
        }
    }

    private static bool IsBackFacing(double normalizedYaw) {
        return normalizedYaw >= 105.0 && normalizedYaw <= 255.0;
    }

    private static double NormalizeAngle360(double deg) {
        double a = deg % 360.0;
        return a < 0.0 ? (a + 360.0) : a;
    }

    private Button MakeStagePillButton(string text, bool isActive) {
        Button btn = new Button {
            Content = text,
            Height = 26,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(10, 0, 10, 0),
            BorderThickness = new Thickness(1),
            Style = (Style)themeDict["RoundedButton"]
        };
        StyleStagePillButton(btn, text, isActive);
        return btn;
    }

    private void StyleStagePillButton(Button btn, string text, bool isActive) {
        if (btn == null) return;
        btn.Content = text;
        if (isActive) {
            btn.Background = BrushFrom("#133345");
            btn.BorderBrush = AccentCyan;
            btn.Foreground = AccentCyan;
        } else {
            btn.Background = BrushFrom("#161E36");
            btn.BorderBrush = BrushFrom("#2D3A61");
            btn.Foreground = TextSecondary;
        }
    }
}
