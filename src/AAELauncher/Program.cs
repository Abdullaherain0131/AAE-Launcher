using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path = System.IO.Path;

[assembly: AssemblyTitle("AAE Launcher")]
[assembly: AssemblyDescription("AAE Minecraft Launcher v8.0 - 3D Skin Stüdyosu, Hazır Mod Paketleri ve Modern Başlatıcı")]
[assembly: AssemblyCompany("Abdullah Asim Ersin")]
[assembly: AssemblyProduct("AAE Launcher")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Abdullah Asim Ersin. MIT License.")]
[assembly: AssemblyVersion("8.0.0.0")]
[assembly: AssemblyFileVersion("8.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2", FrameworkDisplayName = ".NET Framework 4.6.2")]

public static class AAEProgram {
    [STAThread]
    public static void Main(string[] args) {
        try {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        } catch { }
        try {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
        } catch { }

        // Safe WPF rendering with hardware default and automatic software fallback on GPU driver failure
        Application app = new Application();
        app.DispatcherUnhandledException += (s, e) => {
            MessageBox.Show("AAE Launcher hatası:\n" + e.Exception.Message, "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
        string startTab = "home";
        for (int i = 0; i < args.Length - 1; i++) {
            if (args[i].Equals("--tab", StringComparison.OrdinalIgnoreCase)) startTab = args[i + 1].Trim().ToLowerInvariant();
        }
        try {
            app.Run(new AAELauncherWindow(startTab));
        } catch (Exception firstEx) {
            try {
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                app.Run(new AAELauncherWindow(startTab));
            } catch (Exception ex) {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "aae_launcher_err.txt"), firstEx.ToString() + "\n---\n" + ex.ToString());
                MessageBox.Show("AAE Launcher başlatılamadı:\n" + firstEx.Message, "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}

// =========================================================================
// AAE NETBOOST: High-Priority Local TCP_NODELAY Accelerator Tunnel
// Eliminates Windows Nagle 200ms packet buffering & IPv6 DNS fallback delay
// =========================================================================
public class NetBoostTunnel : IDisposable {
    private TcpListener listener;
    private volatile bool running;
    private string targetHost;
    private int targetPort;
    public int LocalPort { get; private set; }

    public NetBoostTunnel(string host, int port) {
        targetHost = host;
        targetPort = port;
        listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Server.NoDelay = true;
        listener.Start();
        LocalPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        running = true;
        Thread acceptThread = new Thread(AcceptLoop) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        acceptThread.Start();
    }

    private void AcceptLoop() {
        IPAddress resolvedIp = null;
        try {
            foreach (IPAddress ip in Dns.GetHostAddresses(targetHost)) {
                if (ip.AddressFamily == AddressFamily.InterNetwork) { resolvedIp = ip; break; }
            }
        } catch { }

        while (running) {
            try {
                TcpClient localClient = listener.AcceptTcpClient();
                Thread t = new Thread(() => HandleClient(localClient, resolvedIp)) {
                    IsBackground = true,
                    Priority = ThreadPriority.Highest
                };
                t.Start();
            } catch {
                if (!running) break;
            }
        }
    }

    private void HandleClient(TcpClient local, IPAddress resolvedIp) {
        TcpClient remote = new TcpClient();
        try {
            local.NoDelay = true;
            local.ReceiveBufferSize = 131072;
            local.SendBufferSize = 131072;

            remote.NoDelay = true;
            remote.ReceiveBufferSize = 131072;
            remote.SendBufferSize = 131072;

            if (resolvedIp != null) remote.Connect(resolvedIp, targetPort);
            else remote.Connect(targetHost, targetPort);

            NetworkStream ls = local.GetStream();
            NetworkStream rs = remote.GetStream();

            Thread up = new Thread(() => Pump(ls, rs)) { IsBackground = true, Priority = ThreadPriority.Highest };
            Thread down = new Thread(() => Pump(rs, ls)) { IsBackground = true, Priority = ThreadPriority.Highest };
            up.Start();
            down.Start();
            up.Join();
            down.Join();
        } catch {
        } finally {
            try { local.Close(); } catch { }
            try { remote.Close(); } catch { }
        }
    }

    private void Pump(Stream src, Stream dst) {
        byte[] buf = new byte[32768];
        try {
            int n;
            while ((n = src.Read(buf, 0, buf.Length)) > 0) {
                dst.Write(buf, 0, n);
            }
        } catch { }
    }

    public void Dispose() {
        running = false;
        try { listener.Stop(); } catch { }
    }
}

public class ServerRowModel {
    public string Name;
    public string Ip;
    public string PingText = "Ölçülmedi";
    public string StatusText = "Hazır";
    public Color PingColor = Color.FromRgb(148, 163, 184);
    public Border RowBorder;
    public TextBlock PingLabel;
    public TextBlock StatusLabel;
    public Border StatusBadge;
}

public class VersionRowModel {
    public string Id;
    public string Engine;
    public bool Installed;
    public string Description;
    public Border RowBorder;
}

// =========================================================================
// MAIN AAE LAUNCHER 3.0 WPF WINDOW — AAA Dark-Violet Glass Gaming UI
// =========================================================================
public partial class AAELauncherWindow : Window {
    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    private static extern uint DnsFlushResolverCache();

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetWindowTextW(IntPtr hWnd, string lpString);

    // Palette harmonized with AAE hexagonal logo (Obsidian / Violet / Cyan / Gold)
    private static readonly SolidColorBrush BgDeep = BrushFrom("#090C15");
    private static readonly SolidColorBrush BgSidebar = BrushFrom("#0D1220");
    private static readonly SolidColorBrush BgCard = BrushFrom("#131A2D");
    private static readonly SolidColorBrush BgCardAlt = BrushFrom("#172038");
    private static readonly SolidColorBrush BgInput = BrushFrom("#0B101D");
    private static readonly SolidColorBrush BorderSubtle = BrushFrom("#222C4A");
    private static readonly SolidColorBrush BorderGlow = BrushFrom("#384878");
    private static readonly SolidColorBrush AccentCyan = BrushFrom("#00E5FF");
    private static readonly SolidColorBrush AccentViolet = BrushFrom("#8B5CF6");
    private static readonly SolidColorBrush AccentGreen = BrushFrom("#10B981");
    private static readonly SolidColorBrush AccentGold = BrushFrom("#F5C451");
    private static readonly SolidColorBrush AccentRose = BrushFrom("#F43F5E");
    private static readonly SolidColorBrush TextPrimary = BrushFrom("#F4F7FF");
    private static readonly SolidColorBrush TextSecondary = BrushFrom("#9AA8C8");
    private static readonly SolidColorBrush TextMuted = BrushFrom("#647499");

    // Paths (100% dynamic per Windows user)
    private string baseDir, appData, launcherDataDir, gameDir, accountsPath, settingsPath;

    // State
    private List<string> offlineAccounts = new List<string>();
    private string selectedAccount = "PROAAE";
    private string selectedVersionId = "AAE-Rust-26.3";
    private string selectedServerIp = null;
    private string selectedListVersionId = "AAE-Rust-26.3";
    private string skinModel = "slim";
    private NetBoostTunnel activeTunnel = null;
    private BitmapImage logoBitmap = null;

    // Resource styles loaded via XamlReader
    private ResourceDictionary themeDict;

    // Shell Controls
    private Grid contentHost;
    private Grid viewHome, viewVersions, viewServers, viewWardrobe, viewSettings, viewTools;
    private Dictionary<string, Button> navButtons = new Dictionary<string, Button>();
    private Dictionary<string, Border> navIndicators = new Dictionary<string, Border>();
    private ComboBox cmbAccounts;
    private TextBlock lblAccountInitial;
    private TextBlock lblStatus;
    private Ellipse statusDot;

    // Home Controls
    private ComboBox cmbHomeVersion;
    private TextBlock lblHeroTitle, lblHeroEngineBadge, lblStatAccount, lblStatEngine;
    private Border updateBannerBorder;
    private TextBlock lblHomeUpdateText;
    private ProgressBar prgHomeUpdate;
    private Button btnHomeUpdateNow;

    // Versions Controls
    private StackPanel pnlVersionsList;
    private List<VersionRowModel> versionRows = new List<VersionRowModel>();
    private ProgressBar prgVersion;
    private TextBlock lblVersionStatus;

    // Servers Controls
    private ToggleButton tglNetBoost;
    private StackPanel pnlServersList;
    private List<ServerRowModel> serverRows = new List<ServerRowModel>();
    private List<Tuple<string, string>> serverEntries = new List<Tuple<string, string>> {
        Tuple.Create("Mineberry Network [PvP & BedWars]", "mc.mineberry.org"),
        Tuple.Create("PikaNetwork [BedWars & SkyWars]", "play.pika-network.net"),
        Tuple.Create("JartexNetwork [Practice & PvP]", "play.jartexnetwork.com"),
        Tuple.Create("BlockDrop Network [Offline PvP]", "mc.blockdrop.org"),
        Tuple.Create("HeraMC [BedWars & Duels]", "play.heramc.net")
    };

    // Wardrobe Controls
    private Image imgSkinPreview, imgCapePreview;
    private TextBox txtMojangSkinUser;
    private Button btnModelSlim, btnModelWide;
    private TextBlock lblWardrobeStatus;

    // Settings Controls
    private ComboBox cmbPresentMode, cmbRenderDist, cmbSimDist, cmbWorkers;
    private ToggleButton cbFullbright, cbZoom, cbFps, cbPing, cbKeys, cbCps, cbArmour, cbLowFire, cbClearWater, cbMouseTweaks, cbPregen, cbGpuCull, cbShadowCache, cbFastSave, cb3dLayers;
    private TextBlock lblSettingsStatus;

    // In-Window Modal Overlay
    private Grid modalOverlay;
    private TextBlock modalTitle, modalPrompt;
    private TextBox modalInput1, modalInput2;
    private StackPanel modalField2Panel;
    private TextBlock modalPrompt2;
    private Action<string, string> modalCallback;

    public AAELauncherWindow() : this("home") { }

    public AAELauncherWindow(string initialTab) {
        baseDir = AppDomain.CurrentDomain.BaseDirectory;
        appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        launcherDataDir = Path.Combine(appData, "horizon-launcher");
        gameDir = Path.Combine(appData, "horizon");
        accountsPath = Path.Combine(launcherDataDir, "accounts.json");
        settingsPath = Path.Combine(launcherDataDir, "settings.json");

        Directory.CreateDirectory(launcherDataDir);
        Directory.CreateDirectory(gameDir);
        Directory.CreateDirectory(Path.Combine(gameDir, "skins"));
        Directory.CreateDirectory(Path.Combine(gameDir, "capes"));

        Title = "AAE Launcher — Abdullah Asim Ersin";
        Width = 1144;
        Height = 708;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanMinimize;
        FontFamily = new FontFamily("Segoe UI");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

        LoadLogoAndIcon();
        LoadThemeResources();
        LoadAccounts();
        BuildRootShell();
        BuildHomeView();
        BuildVersionsView();
        BuildServersView();
        BuildWardrobeView();
        BuildSettingsView();
        BuildStoreAndGalleryView();
        BuildToolsView();
        BuildModalOverlay();
        LoadRealSettingsIntoUI();
        LoadV4Preferences();
        SwitchView(string.IsNullOrEmpty(initialTab) ? "home" : initialTab);

        // Smooth window entrance animation
        Opacity = 0;
        Loaded += (s, e) => {
            DoubleAnimation intro = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(240)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(Window.OpacityProperty, intro);
        };

        Closing += (s, e) => {
            if (activeTunnel != null) { activeTunnel.Dispose(); activeTunnel = null; }
            StopActiveViaProxy();
        };
    }

    private void LoadLogoAndIcon() {
        try {
            string icoPath = Path.Combine(baseDir, "AAE.ico");
            if (File.Exists(icoPath)) {
                Icon = BitmapFrame.Create(new Uri(icoPath, UriKind.Absolute));
            }
        } catch { }
        try {
            string logoPath = Path.Combine(baseDir, "AAE-Logo.png");
            if (File.Exists(logoPath)) {
                byte[] bytes = File.ReadAllBytes(logoPath);
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                logoBitmap = bmp;
            }
        } catch { }
    }

    private void LoadThemeResources() {
        string xaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

  <!-- Modern Dark ScrollBar -->
  <Style TargetType=""ScrollBar"">
    <Setter Property=""Width"" Value=""7""/>
    <Setter Property=""Background"" Value=""Transparent""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""ScrollBar"">
          <Grid Background=""Transparent"" Margin=""1,2"">
            <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType=""Thumb"">
                      <Border Background=""#334166"" CornerRadius=""3.5""/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Modern Sleek Toggle Switch -->
  <Style x:Key=""ToggleSwitchStyle"" TargetType=""ToggleButton"">
    <Setter Property=""Width"" Value=""42""/>
    <Setter Property=""Height"" Value=""22""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""ToggleButton"">
          <Border x:Name=""Track"" CornerRadius=""11"" Background=""#232D4B"" BorderBrush=""#36446E"" BorderThickness=""1"">
            <Ellipse x:Name=""Thumb"" Width=""16"" Height=""16"" Fill=""#9AA8C8"" HorizontalAlignment=""Left"" Margin=""2,0,0,0""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsChecked"" Value=""True"">
              <Setter TargetName=""Track"" Property=""Background"">
                <Setter.Value>
                  <LinearGradientBrush StartPoint=""0,0"" EndPoint=""1,0"">
                    <GradientStop Color=""#7C3AED"" Offset=""0""/>
                    <GradientStop Color=""#00D4FF"" Offset=""1""/>
                  </LinearGradientBrush>
                </Setter.Value>
              </Setter>
              <Setter TargetName=""Track"" Property=""BorderBrush"" Value=""#5500E5FF""/>
              <Setter TargetName=""Thumb"" Property=""HorizontalAlignment"" Value=""Right""/>
              <Setter TargetName=""Thumb"" Property=""Margin"" Value=""0,0,2,0""/>
              <Setter TargetName=""Thumb"" Property=""Fill"" Value=""#FFFFFF""/>
            </Trigger>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""Track"" Property=""Opacity"" Value=""0.92""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Modern Dark Glass ComboBox -->
  <Style x:Key=""ModernComboBox"" TargetType=""ComboBox"">
    <Setter Property=""Foreground"" Value=""#F4F7FF""/>
    <Setter Property=""Background"" Value=""#0D1324""/>
    <Setter Property=""BorderBrush"" Value=""#2A365A""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
    <Setter Property=""Padding"" Value=""12,0,28,0""/>
    <Setter Property=""Height"" Value=""34""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""ComboBox"">
          <Grid>
            <ToggleButton x:Name=""ToggleBtn"" Focusable=""False"" ClickMode=""Press""
                          IsChecked=""{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}"">
              <ToggleButton.Template>
                <ControlTemplate TargetType=""ToggleButton"">
                  <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""#2A365A"" BorderThickness=""1"" CornerRadius=""8"">
                    <Grid>
                      <Grid.ColumnDefinitions>
                        <ColumnDefinition Width=""*""/>
                        <ColumnDefinition Width=""28""/>
                      </Grid.ColumnDefinitions>
                      <Path Grid.Column=""1"" Data=""M 0 0 L 4.5 4.5 L 9 0"" Stroke=""#8BA0C8"" StrokeThickness=""1.6""
                            StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Grid>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property=""IsMouseOver"" Value=""True"">
                      <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#00E5FF""/>
                      <Setter TargetName=""Bd"" Property=""Background"" Value=""#141D35""/>
                    </Trigger>
                    <Trigger Property=""IsChecked"" Value=""True"">
                      <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#8B5CF6""/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
              <ToggleButton.Background>
                <SolidColorBrush Color=""#0E1426""/>
              </ToggleButton.Background>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible=""False"" Content=""{TemplateBinding SelectionBoxItem}""
                              ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}""
                              Margin=""12,0,28,0"" VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
            <Popup x:Name=""Popup"" Placement=""Bottom"" IsOpen=""{TemplateBinding IsDropDownOpen}""
                   AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""Fade"">
              <Border Margin=""0,4,0,0"" MinWidth=""{TemplateBinding ActualWidth}"" MaxHeight=""220""
                      Background=""#11182B"" BorderBrush=""#354570"" BorderThickness=""1"" CornerRadius=""9"" Padding=""4"">
                <ScrollViewer VerticalScrollBarVisibility=""Auto"">
                  <StackPanel IsItemsHost=""True""/>
                </ScrollViewer>
              </Border>
            </Popup>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Setter Property=""ItemContainerStyle"">
      <Setter.Value>
        <Style TargetType=""ComboBoxItem"">
          <Setter Property=""Foreground"" Value=""#E2E8F8""/>
          <Setter Property=""Padding"" Value=""10,7""/>
          <Setter Property=""Cursor"" Value=""Hand""/>
          <Setter Property=""Template"">
            <Setter.Value>
              <ControlTemplate TargetType=""ComboBoxItem"">
                <Border x:Name=""ItemBd"" Background=""Transparent"" CornerRadius=""6"" Padding=""{TemplateBinding Padding}"">
                  <ContentPresenter/>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property=""IsHighlighted"" Value=""True"">
                    <Setter TargetName=""ItemBd"" Property=""Background"" Value=""#253154""/>
                    <Setter Property=""Foreground"" Value=""#00E5FF""/>
                  </Trigger>
                  <Trigger Property=""IsSelected"" Value=""True"">
                    <Setter TargetName=""ItemBd"" Property=""Background"" Value=""#2D2558""/>
                    <Setter Property=""Foreground"" Value=""#FFFFFF""/>
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </Setter.Value>
          </Setter>
        </Style>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Modern Dark TextBox -->
  <Style x:Key=""ModernTextBox"" TargetType=""TextBox"">
    <Setter Property=""Background"" Value=""#0B101E""/>
    <Setter Property=""Foreground"" Value=""#F4F7FF""/>
    <Setter Property=""CaretBrush"" Value=""#00E5FF""/>
    <Setter Property=""BorderBrush"" Value=""#2A365A""/>
    <Setter Property=""BorderThickness"" Value=""1""/>
    <Setter Property=""Padding"" Value=""10,7""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""TextBox"">
          <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                  BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""8"">
            <ScrollViewer x:Name=""PART_ContentHost"" Margin=""2,0""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsKeyboardFocused"" Value=""True"">
              <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#00E5FF""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Modern Gradient ProgressBar -->
  <Style x:Key=""ModernProgressBar"" TargetType=""ProgressBar"">
    <Setter Property=""Height"" Value=""8""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""ProgressBar"">
          <Grid>
            <Border x:Name=""PART_Track"" CornerRadius=""4"" Background=""#161E36"" BorderBrush=""#253154"" BorderThickness=""1""/>
            <Border x:Name=""PART_Indicator"" CornerRadius=""4"" HorizontalAlignment=""Left"">
              <Border.Background>
                <LinearGradientBrush StartPoint=""0,0"" EndPoint=""1,0"">
                  <GradientStop Color=""#8B5CF6"" Offset=""0""/>
                  <GradientStop Color=""#00E5FF"" Offset=""1""/>
                </LinearGradientBrush>
              </Border.Background>
            </Border>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Generic Rounded Action Button -->
  <Style x:Key=""RoundedButton"" TargetType=""Button"">
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""FontWeight"" Value=""SemiBold""/>
    <Setter Property=""FontSize"" Value=""12.5""/>
    <Setter Property=""Foreground"" Value=""#F4F7FF""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
                  BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""9"" Padding=""{TemplateBinding Padding}"">
            <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.88""/>
            </Trigger>
            <Trigger Property=""IsPressed"" Value=""True"">
              <Setter TargetName=""Bd"" Property=""Opacity"" Value=""0.74""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Window Chrome Control Button -->
  <Style x:Key=""ChromeButton"" TargetType=""Button"">
    <Setter Property=""Width"" Value=""32""/>
    <Setter Property=""Height"" Value=""28""/>
    <Setter Property=""Background"" Value=""Transparent""/>
    <Setter Property=""Foreground"" Value=""#9AA8C8""/>
    <Setter Property=""Cursor"" Value=""Hand""/>
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" CornerRadius=""7"">
            <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""Bd"" Property=""Background"" Value=""#222D4C""/>
              <Setter Property=""Foreground"" Value=""#FFFFFF""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key=""CloseChromeButton"" TargetType=""Button"" BasedOn=""{StaticResource ChromeButton}"">
    <Setter Property=""Template"">
      <Setter.Value>
        <ControlTemplate TargetType=""Button"">
          <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" CornerRadius=""7"">
            <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property=""IsMouseOver"" Value=""True"">
              <Setter TargetName=""Bd"" Property=""Background"" Value=""#E11D48""/>
              <Setter Property=""Foreground"" Value=""#FFFFFF""/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
        themeDict = (ResourceDictionary)XamlReader.Parse(xaml);
        Resources.MergedDictionaries.Add(themeDict);
    }

    // =========================================================================
    // ROOT SHELL: Borderless Rounded Window + Top Chrome + Sidebar + Footer
    // =========================================================================
    private void BuildRootShell() {
        Grid outerWrapper = new Grid { Margin = new Thickness(12) };

        Border mainShell = new Border {
            CornerRadius = new CornerRadius(18),
            BorderBrush = BrushFrom("#283457"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Effect = new DropShadowEffect {
                Color = Colors.Black,
                BlurRadius = 22,
                ShadowDepth = 4,
                Opacity = 0.65
            }
        };
        mainShell.Background = new LinearGradientBrush(
            Color.FromRgb(9, 12, 21),
            Color.FromRgb(14, 18, 34),
            new Point(0, 0), new Point(1, 1)
        );

        Grid rootGrid = new Grid();
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });   // Top Chrome Bar
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Body
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });   // Footer

        // --- TOP CHROME BAR ---
        Border topBar = new Border {
            Background = BrushFrom("#0D1221"),
            BorderBrush = BrushFrom("#1E2844"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(18, 0, 14, 0)
        };
        topBar.MouseLeftButtonDown += (s, e) => {
            if (e.ChangedButton == MouseButton.Left) DragMove();
        };

        Grid topGrid = new Grid();
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Brand Lockup (Left)
        StackPanel brandPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (logoBitmap != null) {
            Image imgLogo = new Image {
                Source = logoBitmap, Width = 36, Height = 36, Margin = new Thickness(0, 0, 11, 0)
            };
            RenderOptions.SetBitmapScalingMode(imgLogo, BitmapScalingMode.HighQuality);
            brandPanel.Children.Add(imgLogo);
        }
        StackPanel brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        StackPanel titleLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleLine.Children.Add(new TextBlock {
            Text = "AAE LAUNCHER",
            FontSize = 15, FontWeight = FontWeights.Bold, Foreground = TextPrimary
        });
        Border vBadge = new Border {
            Background = BrushFrom("#221E48"),
            BorderBrush = BrushFrom("#6D4CFF"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 1, 6, 1),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "v8.0", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = AccentCyan }
        };
        titleLine.Children.Add(vBadge);
        brandText.Children.Add(titleLine);
        brandText.Children.Add(new TextBlock {
            Text = "Abdullah Asım Ersin",
            FontSize = 10.5, Foreground = TextMuted, Margin = new Thickness(0, 1, 0, 0)
        });
        brandPanel.Children.Add(brandText);
        Grid.SetColumn(brandPanel, 0);
        topGrid.Children.Add(brandPanel);

        // Right Controls: Account Pill + Window Chrome Buttons
        StackPanel rightBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        // Account Switcher Pill
        Border accPill = new Border {
            Background = BrushFrom("#131A2F"),
            BorderBrush = BrushFrom("#263256"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(8, 4, 6, 4),
            Margin = new Thickness(0, 0, 14, 0)
        };
        StackPanel accRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        Border avatarCircle = new Border {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13),
            Margin = new Thickness(0, 0, 8, 0)
        };
        avatarCircle.Background = new LinearGradientBrush(Color.FromRgb(124, 58, 237), Color.FromRgb(0, 212, 255), 45);
        lblAccountInitial = new TextBlock {
            Text = "P", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        avatarCircle.Child = lblAccountInitial;
        accRow.Children.Add(avatarCircle);

        cmbAccounts = new ComboBox {
            Width = 148, Height = 28, Style = (Style)themeDict["ModernComboBox"]
        };
        RefreshAccountsCombo();
        cmbAccounts.SelectionChanged += (s, e) => {
            if (cmbAccounts.SelectedItem != null) {
                selectedAccount = cmbAccounts.SelectedItem.ToString();
                SaveAccounts();
                UpdateAccountBadges();
                UpdateStatus("Aktif oyuncu profili: " + selectedAccount);
            }
        };
        accRow.Children.Add(cmbAccounts);

        Button btnAddAcc = MakeIconActionButton("+ Ekle", BrushFrom("#7C3AED"), Brushes.White, 62, 28);
        btnAddAcc.Margin = new Thickness(6, 0, 0, 0);
        btnAddAcc.Click += (s, e) => PromptAddAccount();
        accRow.Children.Add(btnAddAcc);

        Button btnDelAcc = MakeIconActionButton("Sil", BrushFrom("#1E2742"), TextSecondary, 44, 28);
        btnDelAcc.Margin = new Thickness(4, 0, 0, 0);
        btnDelAcc.Click += (s, e) => DeleteSelectedAccount();
        accRow.Children.Add(btnDelAcc);

        accPill.Child = accRow;
        rightBar.Children.Add(accPill);

        // Minimize & Close Chrome Buttons
        Button btnMin = new Button {
            Style = (Style)themeDict["ChromeButton"],
            ToolTip = "Simge Durumuna Küçült",
            Content = MakeGlyph("M 0,4 L 10,4", 10, 8, BrushFrom("#9AA8C8"), 1.6)
        };
        btnMin.Click += (s, e) => WindowState = WindowState.Minimized;

        Button btnClose = new Button {
            Style = (Style)themeDict["CloseChromeButton"],
            Margin = new Thickness(4, 0, 0, 0),
            ToolTip = "Kapat",
            Content = MakeGlyph("M 1,1 L 9,9 M 9,1 L 1,9", 10, 10, BrushFrom("#CBD5E1"), 1.6)
        };
        btnClose.Click += (s, e) => Close();

        rightBar.Children.Add(btnMin);
        rightBar.Children.Add(btnClose);
        Grid.SetColumn(rightBar, 2);
        topGrid.Children.Add(rightBar);

        topBar.Child = topGrid;
        Grid.SetRow(topBar, 0);
        rootGrid.Children.Add(topBar);

        // --- BODY (SIDEBAR + CONTENT) ---
        Grid bodyGrid = new Grid();
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(226) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left Sidebar
        Border sidebar = new Border {
            Background = BgSidebar,
            BorderBrush = BrushFrom("#1B243E"),
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(12, 16, 12, 14)
        };
        DockPanel sideDock = new DockPanel { LastChildFill = false };

        TextBlock navHeader = new TextBlock {
            Text = "MENÜ", FontSize = 10, FontWeight = FontWeights.Bold,
            Foreground = TextMuted, Margin = new Thickness(10, 0, 0, 10)
        };
        DockPanel.SetDock(navHeader, Dock.Top);
        sideDock.Children.Add(navHeader);

        StackPanel navStack = new StackPanel();
        navStack.Children.Add(MakeNavItem("home", "Ana Sayfa", "M 2,8 L 8,2 L 14,8 M 4,7 V 14 H 12 V 7"));
        navStack.Children.Add(MakeNavItem("versions", "Sürümler", "M 8,2 L 14,5.5 L 8,9 L 2,5.5 Z M 2,9 L 8,12.5 L 14,9"));
        navStack.Children.Add(MakeNavItem("servers", "Sunucular", "M 2,4 H 14 V 7 H 2 Z M 2,9.5 H 14 V 12.5 H 2 Z"));
        navStack.Children.Add(MakeNavItem("wardrobe", "Skin & Pelerin", "M 5,2 L 8,4 L 11,2 L 14,5 L 12,7.5 L 11,6.5 V 14 H 5 V 6.5 L 4,7.5 L 2,5 Z"));
        navStack.Children.Add(MakeNavItem("store", "Modlar & Galeri", "M 3,4 H 13 L 12,13 H 4 Z M 6,4 V 2.5 H 10 V 4"));
        navStack.Children.Add(MakeNavItem("settings", "Ayarlar", "M 2,4 H 14 M 2,8 H 14 M 2,12 H 14 M 5,2.5 V 5.5 M 11,6.5 V 9.5 M 7,10.5 V 13.5"));
        navStack.Children.Add(MakeNavItem("tools", "Araçlar", "M 3,3 H 13 V 13 H 3 Z M 6,6 H 10 V 10 H 6 Z"));
        DockPanel.SetDock(navStack, Dock.Top);
        sideDock.Children.Add(navStack);

        // Quick Tools Card at bottom of sidebar
        Border quickCard = new Border {
            Background = BgCard,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12)
        };
        StackPanel quickStack = new StackPanel();
        quickStack.Children.Add(new TextBlock {
            Text = "HIZLI ERİŞİM", FontSize = 10, FontWeight = FontWeights.Bold,
            Foreground = AccentCyan, Margin = new Thickness(0, 0, 0, 10)
        });

        Button btnDns = MakeQuickToolButton("Bağlantıyı Yenile", "M 8,2 L 13,4 V 8 C 13,11.2 10.8,13.4 8,14.5 C 5.2,13.4 3,11.2 3,8 V 4 Z", AccentCyan);
        btnDns.Click += (s, e) => {
            try { DnsFlushResolverCache(); UpdateStatus("Bağlantı önbelleği temizlendi."); }
            catch (Exception ex) { UpdateStatus("Bağlantı yenilenemedi: " + ex.Message); }
        };

        Button btnFolder = MakeQuickToolButton("Oyun Klasörü", "M 2,4 H 6.5 L 8,5.5 H 14 V 13 H 2 Z", TextSecondary);
        btnFolder.Margin = new Thickness(0, 6, 0, 0);
        btnFolder.Click += (s, e) => {
            try { Process.Start("explorer.exe", gameDir); } catch { }
        };

        Button btnFastLaunch = MakeQuickToolButton("Hemen Oyna", "M 4,3 L 13,8 L 4,13 Z", AccentGreen);
        btnFastLaunch.Margin = new Thickness(0, 6, 0, 0);
        btnFastLaunch.Background = BrushFrom("#122B29");
        btnFastLaunch.BorderBrush = BrushFrom("#1F5A4F");
        btnFastLaunch.Click += (s, e) => LaunchSelectedVersion(null, false);

        quickStack.Children.Add(btnDns);
        quickStack.Children.Add(btnFolder);
        quickStack.Children.Add(btnFastLaunch);
        quickCard.Child = quickStack;
        DockPanel.SetDock(quickCard, Dock.Bottom);
        sideDock.Children.Add(quickCard);

        sidebar.Child = sideDock;
        Grid.SetColumn(sidebar, 0);
        bodyGrid.Children.Add(sidebar);

        // Main Content Host
        contentHost = new Grid { Margin = new Thickness(24, 20, 24, 18) };
        Grid.SetColumn(contentHost, 1);
        bodyGrid.Children.Add(contentHost);

        Grid.SetRow(bodyGrid, 1);
        rootGrid.Children.Add(bodyGrid);

        // --- FOOTER BAR ---
        Border footer = new Border {
            Background = BrushFrom("#0A0D18"),
            BorderBrush = BrushFrom("#1B243E"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(18, 0, 18, 0)
        };
        Grid footGrid = new Grid();
        footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        StackPanel statusPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        statusDot = new Ellipse { Width = 7, Height = 7, Fill = AccentGreen, Margin = new Thickness(0, 0, 8, 0) };
        lblStatus = new TextBlock {
            Text = "Hazır — Oyuna başlamak için OYNA'ya tıkla",
            FontSize = 11.5, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center
        };
        statusPanel.Children.Add(statusDot);
        statusPanel.Children.Add(lblStatus);
        Grid.SetColumn(statusPanel, 0);
        footGrid.Children.Add(statusPanel);

        TextBlock lblCopy = new TextBlock {
            Text = "© 2026 Abdullah Asim Ersin  •  MIT",
            FontSize = 11, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(lblCopy, 1);
        footGrid.Children.Add(lblCopy);

        footer.Child = footGrid;
        Grid.SetRow(footer, 2);
        rootGrid.Children.Add(footer);

        // Wrap optional custom background + rootGrid + modalOverlay inside mainShell
        Grid shellLayers = new Grid();
        shellBgImage = new Image { Stretch = Stretch.UniformToFill, Opacity = 0.28, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(shellBgImage, BitmapScalingMode.HighQuality);
        shellBgScrim = new Border { Background = new SolidColorBrush(Color.FromArgb(150, 9, 12, 22)), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        shellLayers.Children.Add(shellBgImage);
        shellLayers.Children.Add(shellBgScrim);
        shellLayers.Children.Add(rootGrid);

        modalOverlay = new Grid {
            Background = new SolidColorBrush(Color.FromArgb(175, 5, 7, 14)),
            Visibility = Visibility.Collapsed
        };
        shellLayers.Children.Add(modalOverlay);

        mainShell.Child = shellLayers;
        outerWrapper.Children.Add(mainShell);
        Content = outerWrapper;
    }

    private UIElement MakeNavItem(string key, string label, string iconPath) {
        Grid row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        Border indicator = new Border {
            Width = 3, Height = 20, CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Background = AccentCyan, Visibility = Visibility.Hidden,
            Margin = new Thickness(2, 0, 0, 0)
        };
        navIndicators[key] = indicator;

        Button btn = new Button {
            Height = 40,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Foreground = TextSecondary,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 0, 10, 0),
            Cursor = Cursors.Hand
        };

        StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(MakeGlyph(iconPath, 16, 16, TextSecondary, 1.55));
        sp.Children.Add(new TextBlock {
            Text = label, FontSize = 13, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
        });
        btn.Content = sp;

        // Custom template for smooth hover
        string btnTpl = @"
<ControlTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation"" xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"" TargetType=""Button"">
  <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" BorderBrush=""{TemplateBinding BorderBrush}""
          BorderThickness=""{TemplateBinding BorderThickness}"" CornerRadius=""10"" Padding=""{TemplateBinding Padding}"">
    <ContentPresenter VerticalAlignment=""Center"" HorizontalAlignment=""Left""/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property=""IsMouseOver"" Value=""True"">
      <Setter TargetName=""Bd"" Property=""Background"" Value=""#172038""/>
      <Setter TargetName=""Bd"" Property=""BorderBrush"" Value=""#2E3E6B""/>
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>";
        btn.Template = (ControlTemplate)XamlReader.Parse(btnTpl);
        btn.Click += (s, e) => SwitchView(key);
        navButtons[key] = btn;

        row.Children.Add(btn);
        row.Children.Add(indicator);
        return row;
    }

    private Button MakeQuickToolButton(string text, string iconPath, Brush iconBrush) {
        Button btn = new Button {
            Height = 32,
            Background = BrushFrom("#1A233D"),
            BorderBrush = BrushFrom("#283559"),
            BorderThickness = new Thickness(1),
            Foreground = TextPrimary,
            Padding = new Thickness(10, 0, 10, 0),
            Style = (Style)themeDict["RoundedButton"]
        };
        StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(MakeGlyph(iconPath, 14, 14, iconBrush, 1.5));
        sp.Children.Add(new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        btn.Content = sp;
        return btn;
    }

    private void SwitchView(string key) {
        var views = new Dictionary<string, Grid> {
            { "home", viewHome },
            { "versions", viewVersions },
            { "servers", viewServers },
            { "wardrobe", viewWardrobe },
            { "store", viewStore },
            { "settings", viewSettings },
            { "tools", viewTools }
        };

        foreach (var kv in views) {
            bool active = kv.Key == key;
            kv.Value.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active) {
                CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                DoubleAnimation fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
                kv.Value.BeginAnimation(UIElement.OpacityProperty, fade);

                TranslateTransform tt = kv.Value.RenderTransform as TranslateTransform;
                if (tt == null) {
                    tt = new TranslateTransform();
                    kv.Value.RenderTransform = tt;
                }
                DoubleAnimation slide = new DoubleAnimation(14.0, 0.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
                tt.BeginAnimation(TranslateTransform.YProperty, slide);
            }
        }

        foreach (var kv in navButtons) {
            bool active = kv.Key == key;
            kv.Value.Background = active ? BrushFrom("#19213D") : Brushes.Transparent;
            kv.Value.BorderBrush = active ? BrushFrom("#2F3E6E") : Brushes.Transparent;
            kv.Value.Foreground = active ? TextPrimary : TextSecondary;
            navIndicators[kv.Key].Visibility = active ? Visibility.Visible : Visibility.Hidden;

            StackPanel sp = kv.Value.Content as StackPanel;
            if (sp != null && sp.Children.Count > 0) {
                System.Windows.Shapes.Path glyph = sp.Children[0] as System.Windows.Shapes.Path;
                if (glyph != null) glyph.Stroke = active ? AccentCyan : TextSecondary;
            }
        }

        if (key == "wardrobe") RefreshWardrobePreviews();
    }

    // =========================================================================
    // VIEW 1: HOME (Hero Banner + Quick Stats + 3 Glass Feature Cards)
    // =========================================================================
    private void BuildHomeView() {
        viewHome = new Grid();
        viewHome.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewHome.RowDefinitions.Add(new RowDefinition { Height = new GridLength(286) });
        viewHome.RowDefinitions.Add(new RowDefinition { Height = new GridLength(68) });
        viewHome.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // --- UPDATE AVAILABLE BANNER (Collapsed until newer GitHub release found) ---
        updateBannerBorder = new Border {
            Visibility = Visibility.Collapsed,
            CornerRadius = new CornerRadius(12),
            BorderBrush = BrushFrom("#5B45B8"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 12)
        };
        updateBannerBorder.Background = new LinearGradientBrush(
            Color.FromRgb(28, 22, 64),
            Color.FromRgb(14, 34, 58),
            new Point(0, 0), new Point(1, 0)
        );
        Grid updGrid = new Grid();
        updGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        updGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        StackPanel updLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        StackPanel updTitleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        updTitleRow.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = AccentCyan, Margin = new Thickness(0, 0, 8, 0) });
        lblHomeUpdateText = new TextBlock {
            Text = "Yeni sürüm mevcut!", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = TextPrimary
        };
        updTitleRow.Children.Add(lblHomeUpdateText);
        updLeft.Children.Add(updTitleRow);

        prgHomeUpdate = new ProgressBar {
            Minimum = 0, Maximum = 100, Value = 0, Height = 6,
            Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed,
            Style = (Style)themeDict["ModernProgressBar"]
        };
        updLeft.Children.Add(prgHomeUpdate);
        Grid.SetColumn(updLeft, 0);
        updGrid.Children.Add(updLeft);

        btnHomeUpdateNow = MakeIconActionButton("Şimdi Güncelle", AccentGreen, Brushes.White, 134, 32);
        btnHomeUpdateNow.Click += (s, e) => TriggerPendingSelfUpdate();
        Grid.SetColumn(btnHomeUpdateNow, 1);
        updGrid.Children.Add(btnHomeUpdateNow);

        updateBannerBorder.Child = updGrid;
        Grid.SetRow(updateBannerBorder, 0);
        viewHome.Children.Add(updateBannerBorder);

        // --- HERO BANNER CARD ---
        Border heroCard = new Border {
            CornerRadius = new CornerRadius(16),
            BorderBrush = BrushFrom("#324272"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true
        };
        heroCard.Background = new LinearGradientBrush(
            new GradientStopCollection {
                new GradientStop(Color.FromRgb(26, 20, 58), 0.0),
                new GradientStop(Color.FromRgb(16, 23, 46), 0.55),
                new GradientStop(Color.FromRgb(11, 25, 44), 1.0)
            },
            new Point(0, 0), new Point(1, 1)
        );

        Grid heroGrid = new Grid();

        // Ambient decorative radial glow (top-right cyan/violet nebula)
        Ellipse glowViolet = new Ellipse {
            Width = 340, Height = 340,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -130, -40, 0),
            IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(72, 139, 92, 246), Color.FromArgb(0, 139, 92, 246))
        };
        Ellipse glowCyan = new Ellipse {
            Width = 280, Height = 280,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 50, -120),
            IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(55, 0, 229, 255), Color.FromArgb(0, 0, 229, 255))
        };
        heroGrid.Children.Add(glowViolet);
        heroGrid.Children.Add(glowCyan);

        // Subtle right-side AAE Emblem Watermark with gentle breathing aura & float
        if (logoBitmap != null) {
            DropShadowEffect logoGlow = new DropShadowEffect { Color = Color.FromRgb(0, 229, 255), BlurRadius = 26, ShadowDepth = 0, Opacity = 0.32 };
            TranslateTransform logoFloat = new TranslateTransform();
            Image emblem = new Image {
                Source = logoBitmap, Width = 178, Height = 178,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 32, 0), Opacity = 0.94,
                IsHitTestVisible = false,
                Effect = logoGlow,
                RenderTransform = logoFloat
            };
            RenderOptions.SetBitmapScalingMode(emblem, BitmapScalingMode.HighQuality);
            SineEase sine = new SineEase { EasingMode = EasingMode.EaseInOut };
            logoGlow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(22, 38, TimeSpan.FromSeconds(2.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = sine });
            logoGlow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.24, 0.52, TimeSpan.FromSeconds(2.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = sine });
            logoFloat.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, 4, TimeSpan.FromSeconds(2.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = sine });
            heroGrid.Children.Add(emblem);
        }

        // Left Hero Content
        StackPanel heroContent = new StackPanel {
            Margin = new Thickness(28, 24, 230, 22),
            VerticalAlignment = VerticalAlignment.Center
        };

        Border enginePill = new Border {
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = BrushFrom("#1C254A"),
            BorderBrush = BrushFrom("#3D528F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 4, 12, 4),
            Margin = new Thickness(0, 0, 0, 12)
        };
        StackPanel pillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        pillRow.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = AccentCyan, Margin = new Thickness(0, 0, 7, 0) });
        lblHeroEngineBadge = new TextBlock {
            Text = "AAE HIZLI MOTOR", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = AccentCyan
        };
        pillRow.Children.Add(lblHeroEngineBadge);
        enginePill.Child = pillRow;
        heroContent.Children.Add(enginePill);

        lblHeroTitle = new TextBlock {
            Text = "AAE Minecraft 26.3",
            FontSize = 32, FontWeight = FontWeights.Bold, Foreground = Brushes.White
        };
        heroContent.Children.Add(lblHeroTitle);

        heroContent.Children.Add(new TextBlock {
            Text = "Tek tıkla aç, takılmadan oyna. Tüm sürümler, skinler ve sunucular tek yerde.",
            FontSize = 13.5, Foreground = BrushFrom("#C2CEE8"), TextWrapping = TextWrapping.Wrap,
            LineHeight = 20, Margin = new Thickness(0, 8, 0, 22)
        });

        // Version Picker + Glowing Animated PLAY CTA
        StackPanel ctaRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        StackPanel verBox = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        verBox.Children.Add(new TextBlock { Text = "SÜRÜM SEÇİMİ", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = TextMuted, Margin = new Thickness(2, 0, 0, 4) });
        cmbHomeVersion = new ComboBox { Width = 242, Height = 44, Style = (Style)themeDict["ModernComboBox"] };
        RefreshInstalledVersionsDropdown();
        cmbHomeVersion.SelectionChanged += (s, e) => {
            if (cmbHomeVersion.SelectedItem != null) {
                selectedVersionId = cmbHomeVersion.SelectedItem.ToString();
                bool isRust = selectedVersionId.StartsWith("AAE-Rust");
                lblHeroTitle.Text = isRust ? "AAE Minecraft 26.3" : "Minecraft " + selectedVersionId;
                lblHeroEngineBadge.Text = isRust ? "AAE HIZLI MOTOR" : "MINECRAFT JAVA";
                if (lblStatEngine != null) lblStatEngine.Text = isRust ? "AAE 26.3" : selectedVersionId;
            }
        };
        verBox.Children.Add(cmbHomeVersion);
        ctaRow.Children.Add(verBox);

        DropShadowEffect playGlow = new DropShadowEffect { Color = Color.FromRgb(16, 185, 129), BlurRadius = 18, ShadowDepth = 0, Opacity = 0.42 };
        TranslateTransform playLift = new TranslateTransform();
        Button btnPlay = new Button {
            Width = 210, Height = 46, Margin = new Thickness(0, 15, 0, 0),
            Cursor = Cursors.Hand, Foreground = Brushes.White,
            BorderBrush = BrushFrom("#34D399"), BorderThickness = new Thickness(1),
            Style = (Style)themeDict["RoundedButton"],
            Effect = playGlow,
            RenderTransform = playLift
        };
        btnPlay.Background = new LinearGradientBrush(Color.FromRgb(16, 185, 129), Color.FromRgb(6, 168, 128), 0);
        SineEase playSine = new SineEase { EasingMode = EasingMode.EaseInOut };
        playGlow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(16, 28, TimeSpan.FromSeconds(1.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = playSine });
        playGlow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.36, 0.72, TimeSpan.FromSeconds(1.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = playSine });
        btnPlay.MouseEnter += (s, e) => playLift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2, TimeSpan.FromMilliseconds(140)));
        btnPlay.MouseLeave += (s, e) => playLift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)));

        StackPanel playInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        playInner.Children.Add(MakeFilledGlyph("M 3,2 L 13,8 L 3,14 Z", 14, 14, Brushes.White));
        playInner.Children.Add(new TextBlock { Text = "OYNA", FontSize = 15.5, FontWeight = FontWeights.Bold, Margin = new Thickness(10, 0, 0, 0) });
        btnPlay.Content = playInner;
        btnPlay.Click += (s, e) => LaunchSelectedVersion(null, false);
        ctaRow.Children.Add(btnPlay);

        heroContent.Children.Add(ctaRow);

        heroGrid.Children.Add(heroContent);
        heroCard.Child = heroGrid;
        Grid.SetRow(heroCard, 1);
        viewHome.Children.Add(heroCard);

        // --- QUICK STATS STRIP ---
        Grid statsGrid = new Grid { Margin = new Thickness(0, 12, 0, 12) };
        for (int i = 0; i < 4; i++) statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        lblStatAccount = AddStatChip(statsGrid, 0, "OYUNCU", selectedAccount, AccentCyan);
        lblStatEngine = AddStatChip(statsGrid, 1, "SÜRÜM", "AAE 26.3", AccentViolet);
        AddStatChip(statsGrid, 2, "BAĞLANTI", "Düşük Ping Hazır", AccentGreen);
        AddStatChip(statsGrid, 3, "AKICILIK", "Sınırsız FPS", AccentGold);

        Grid.SetRow(statsGrid, 2);
        viewHome.Children.Add(statsGrid);

        // --- 3 GLASS FEATURE CARDS (Plain, Beginner-Friendly Turkish) ---
        Grid cardsGrid = new Grid();
        cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        Border c1 = MakeGlassFeatureCard("Akıcı Oyun", AccentViolet,
            "M 2,12 L 6,7 L 9,10 L 14,4",
            new[] {
                "Eski PC'de bile yüksek FPS",
                "Takılmasız dünya yükleme",
                "Hızlı kaydetme ve açılış"
            });
        Border c2 = MakeGlassFeatureCard("Düşük Ping", AccentCyan,
            "M 9,1 L 3,9 H 8 L 7,15 L 13,7 H 8 Z",
            new[] {
                "Sunucularda daha akıcı bağlantı",
                "Tek tıkla sunucuya giriş",
                "Tüm eski sunucu sürümleriyle uyumlu"
            });
        Border c3 = MakeGlassFeatureCard("Her Şey Hazır", AccentGold,
            "M 8,2 L 14,5.5 L 8,9 L 2,5.5 Z M 2,9 L 8,12.5 L 14,9",
            new[] {
                "Sınırsız ücretsiz hesap",
                "Tek tıkla skin, pelerin ve mod",
                "Otomatik Java ve güncelleyici"
            });

        Grid.SetColumn(c1, 0);
        Grid.SetColumn(c2, 2);
        Grid.SetColumn(c3, 4);
        cardsGrid.Children.Add(c1);
        cardsGrid.Children.Add(c2);
        cardsGrid.Children.Add(c3);

        Grid.SetRow(cardsGrid, 3);
        viewHome.Children.Add(cardsGrid);
        contentHost.Children.Add(viewHome);
    }

    private TextBlock AddStatChip(Grid parent, int col, string label, string value, Brush accent) {
        Border b = new Border {
            Background = BgCard,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 6, 12, 6),
            Margin = new Thickness(col == 0 ? 0 : 6, 0, col == 3 ? 0 : 6, 0)
        };
        StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(new TextBlock { Text = label, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = TextMuted });
        TextBlock val = new TextBlock { Text = value, FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = accent, Margin = new Thickness(0, 1, 0, 0) };
        sp.Children.Add(val);
        b.Child = sp;
        Grid.SetColumn(b, col);
        parent.Children.Add(b);
        return val;
    }

    private Border MakeGlassFeatureCard(string title, Brush accent, string iconData, string[] bullets) {
        TranslateTransform lift = new TranslateTransform();
        Border card = new Border {
            Background = BgCard,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            ClipToBounds = true,
            RenderTransform = lift
        };
        card.MouseEnter += (s, e) => {
            card.Background = BrushFrom("#17203A");
            card.BorderBrush = accent;
            lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2.5, TimeSpan.FromMilliseconds(150)));
        };
        card.MouseLeave += (s, e) => {
            card.Background = BgCard;
            card.BorderBrush = BorderSubtle;
            lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)));
        };
        DockPanel dp = new DockPanel();
        Border topAccent = new Border { Height = 3, Background = accent };
        DockPanel.SetDock(topAccent, Dock.Top);
        dp.Children.Add(topAccent);

        StackPanel body = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
        StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
        Border iconBox = new Border {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(8),
            Background = BrushFrom("#1B243E"), Margin = new Thickness(0, 0, 10, 0),
            Child = MakeGlyph(iconData, 14, 14, accent, 1.7)
        };
        head.Children.Add(iconBox);
        head.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(head);

        foreach (string line in bullets) {
            Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Ellipse dot = new Ellipse { Width = 5, Height = 5, Fill = accent, Margin = new Thickness(2, 5, 9, 0), VerticalAlignment = VerticalAlignment.Top };
            TextBlock tb = new TextBlock { Text = line, FontSize = 11.6, Foreground = TextSecondary, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(dot, 0);
            Grid.SetColumn(tb, 1);
            row.Children.Add(dot);
            row.Children.Add(tb);
            body.Children.Add(row);
        }

        dp.Children.Add(body);
        card.Child = dp;
        return card;
    }

    // =========================================================================
    // VIEW 2: VERSIONS (RUST + JAVA MULTI-VERSION MANAGER)
    // =========================================================================
    private void BuildVersionsView() {
        viewVersions = new Grid { Visibility = Visibility.Collapsed };
        viewVersions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewVersions.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        viewVersions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        StackPanel head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(new TextBlock { Text = "SÜRÜMLER", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextPrimary });
        head.Children.Add(new TextBlock {
            Text = "Oynamak istediğin sürümü seç, indir ve hemen başlat.",
            FontSize = 12, Foreground = TextSecondary, Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetRow(head, 0);
        viewVersions.Children.Add(head);

        // Glass List Container
        Border listCard = new Border {
            Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(10)
        };
        DockPanel listDock = new DockPanel();
        Grid colHead = new Grid { Margin = new Thickness(14, 2, 18, 8) };
        colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
        colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
        colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        colHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        TextBlock ch0 = new TextBlock { Text = "SÜRÜM", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted };
        TextBlock ch1 = new TextBlock { Text = "MOTOR / TÜR", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted };
        TextBlock ch2 = new TextBlock { Text = "AÇIKLAMA", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted };
        TextBlock ch3 = new TextBlock { Text = "DURUM", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(ch0, 0); Grid.SetColumn(ch1, 1); Grid.SetColumn(ch2, 2); Grid.SetColumn(ch3, 3);
        colHead.Children.Add(ch0); colHead.Children.Add(ch1); colHead.Children.Add(ch2); colHead.Children.Add(ch3);
        DockPanel.SetDock(colHead, Dock.Top);
        listDock.Children.Add(colHead);

        ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        pnlVersionsList = new StackPanel();
        sv.Content = pnlVersionsList;
        listDock.Children.Add(sv);
        listCard.Child = listDock;
        Grid.SetRow(listCard, 1);
        viewVersions.Children.Add(listCard);

        PopulateVersionsList();

        // Bottom Action & Progress Area
        StackPanel bottom = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };

        Button btnInstall = MakeIconActionButton("Seçili Sürümü İndir", BrushFrom("#7C3AED"), Brushes.White, 175, 38);
        btnInstall.Click += (s, e) => DownloadSelectedJavaVersion();

        Button btnTurbo = MakeIconActionButton("Hızlı Mod Paketi", BrushFrom("#0E7490"), Brushes.White, 175, 38);
        btnTurbo.Margin = new Thickness(8, 0, 0, 0);
        btnTurbo.Click += (s, e) => InstallTurboJavaPack();

        Button btnPlayVer = MakeIconActionButton("Seçili Sürümle Oyna", AccentGreen, Brushes.White, 170, 38);
        btnPlayVer.Margin = new Thickness(8, 0, 0, 0);
        btnPlayVer.Click += (s, e) => {
            if (string.IsNullOrEmpty(selectedListVersionId)) return;
            selectedVersionId = selectedListVersionId;
            LaunchSelectedVersion(null, false);
        };

        Button btnRefresh = MakeIconActionButton("Yenile", BgCardAlt, TextPrimary, 95, 38);
        btnRefresh.Margin = new Thickness(8, 0, 0, 0);
        btnRefresh.Click += (s, e) => { PopulateVersionsList(); RefreshInstalledVersionsDropdown(); };

        actions.Children.Add(btnInstall);
        actions.Children.Add(btnTurbo);
        actions.Children.Add(btnPlayVer);
        actions.Children.Add(btnRefresh);
        bottom.Children.Add(actions);

        prgVersion = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Style = (Style)themeDict["ModernProgressBar"] };
        bottom.Children.Add(prgVersion);

        lblVersionStatus = new TextBlock {
            Text = "Hazır. İndirmek istediğiniz Java sürümünü seçip 'İndir / Hazırla' düğmesine tıklayın.",
            FontSize = 11.5, Foreground = TextSecondary, Margin = new Thickness(2, 7, 0, 0)
        };
        bottom.Children.Add(lblVersionStatus);

        Grid.SetRow(bottom, 2);
        viewVersions.Children.Add(bottom);
        contentHost.Children.Add(viewVersions);
    }

    private void PopulateVersionsList() {
        pnlVersionsList.Children.Clear();
        versionRows.Clear();

        string rustVer = ResolveSelectedRustVersion();
        bool rustReady = !string.IsNullOrEmpty(rustVer);
        AddVersionRow("AAE-Rust-26.3", "Rust + Vulkan/DX12", rustReady, "Ultra Akıcı Motor (26.3) • 4.962 Ses Hazır");

        string[][] catalog = new string[][] {
            new[] { "1.21.4", "Java Edition (Release)", "En güncel kararlı Minecraft Java sürümü" },
            new[] { "1.21.1", "Java Edition (Release)", "Popüler sunucu ve modern mod sürümü" },
            new[] { "1.20.4", "Java Edition (Release)", "Yaygın çok oyunculu sürümü" },
            new[] { "1.20.1", "Java Edition (Release)", "Klasik modern sürüm" },
            new[] { "1.19.4", "Java Edition (Release)", "Hızlı PvP / SMP sürümü" },
            new[] { "1.16.5", "Java Edition (Release)", "Nether Update / PvP sunucuları" },
            new[] { "1.12.2", "Java Edition (Release)", "Klasik hafif Java sürümü" },
            new[] { "1.8.9",  "Java Edition (PvP)",     "Efsanevi 1.8.9 BedWars & PvP sürümü" }
        };

        string mcVersionsDir = Path.Combine(launcherDataDir, @"minecraft\versions");
        // Show installed Fabric Turbo profiles right below AAE-Rust-26.3
        if (Directory.Exists(mcVersionsDir)) {
            foreach (string d in Directory.GetDirectories(mcVersionsDir)) {
                string fid = Path.GetFileName(d);
                if (fid.StartsWith("fabric-", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(d, fid + ".jar")) &&
                    File.Exists(Path.Combine(d, fid + ".json"))) {
                    AddVersionRow(fid, "Fabric + Turbo Modlar", true, "Sodium, Lithium, FerriteCore performans paketi");
                }
            }
        }
        foreach (string[] item in catalog) {
            string id = item[0];
            bool installed = File.Exists(Path.Combine(mcVersionsDir, id, id + ".jar")) &&
                             File.Exists(Path.Combine(mcVersionsDir, id, id + ".json"));
            AddVersionRow(id, item[1], installed, item[2]);
        }

        SelectVersionRow(selectedListVersionId);
    }

    private void AddVersionRow(string id, string engine, bool installed, string desc) {
        VersionRowModel model = new VersionRowModel { Id = id, Engine = engine, Installed = installed, Description = desc };

        Border row = new Border {
            Background = BrushFrom("#0F1526"),
            BorderBrush = BrushFrom("#1F2A46"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 11, 14, 11),
            Margin = new Thickness(0, 3, 0, 3),
            Cursor = Cursors.Hand
        };
        Grid g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });

        TextBlock tId = new TextBlock { Text = id, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = id.StartsWith("AAE") ? AccentCyan : TextPrimary, VerticalAlignment = VerticalAlignment.Center };
        TextBlock tEng = new TextBlock { Text = engine, FontSize = 12, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center };
        TextBlock tDesc = new TextBlock { Text = desc, FontSize = 11.8, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

        Border badge = new Border {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 3),
            Background = installed ? BrushFrom("#102F26") : BrushFrom("#1E2440"),
            BorderBrush = installed ? BrushFrom("#10B981") : BrushFrom("#3B4770"),
            BorderThickness = new Thickness(1),
            Child = new TextBlock {
                Text = installed ? "Kurulu" : "İndirilebilir",
                FontSize = 10.5, FontWeight = FontWeights.Bold,
                Foreground = installed ? AccentGreen : TextSecondary
            }
        };

        Grid.SetColumn(tId, 0);
        Grid.SetColumn(tEng, 1);
        Grid.SetColumn(tDesc, 2);
        Grid.SetColumn(badge, 3);
        g.Children.Add(tId);
        g.Children.Add(tEng);
        g.Children.Add(tDesc);
        g.Children.Add(badge);

        row.Child = g;
        row.MouseLeftButtonDown += (s, e) => SelectVersionRow(id);
        row.MouseEnter += (s, e) => { if (selectedListVersionId != id) { row.Background = BrushFrom("#141D35"); row.BorderBrush = BrushFrom("#2F3F6B"); } };
        row.MouseLeave += (s, e) => { if (selectedListVersionId != id) { row.Background = BrushFrom("#0F1526"); row.BorderBrush = BrushFrom("#1F2A46"); } };
        model.RowBorder = row;
        versionRows.Add(model);
        pnlVersionsList.Children.Add(row);
    }

    private void SelectVersionRow(string id) {
        selectedListVersionId = id;
        foreach (var r in versionRows) {
            bool sel = r.Id == id;
            r.RowBorder.Background = sel ? BrushFrom("#1A2342") : BrushFrom("#0F1526");
            r.RowBorder.BorderBrush = sel ? AccentCyan : BrushFrom("#1F2A46");
        }
    }

    private void RefreshInstalledVersionsDropdown() {
        if (cmbHomeVersion == null) return;
        string prev = cmbHomeVersion.SelectedItem != null ? cmbHomeVersion.SelectedItem.ToString() : selectedVersionId;
        cmbHomeVersion.Items.Clear();
        cmbHomeVersion.Items.Add("AAE-Rust-26.3");
        string mcVersionsDir = Path.Combine(launcherDataDir, @"minecraft\versions");
        if (Directory.Exists(mcVersionsDir)) {
            foreach (string d in Directory.GetDirectories(mcVersionsDir)) {
                string id = Path.GetFileName(d);
                if (id != "26.3" && File.Exists(Path.Combine(d, id + ".jar"))) {
                    cmbHomeVersion.Items.Add(id);
                }
            }
        }
        int idx = cmbHomeVersion.Items.IndexOf(prev);
        cmbHomeVersion.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private static bool IsWindowsX64LibraryAllowed(string relPath) {
        if (string.IsNullOrEmpty(relPath)) return false;
        string p = relPath.ToLowerInvariant();
        if (p.Contains("natives-linux") || p.Contains("natives-macos") || p.Contains("natives-osx") ||
            p.Contains("natives-freebsd") || p.Contains("natives-arm64") || p.Contains("natives-windows-arm64") ||
            p.Contains("natives-windows-x86") || p.Contains("natives-windows-32")) {
            return false;
        }
        return true;
    }

    private static bool IsWindowsNativeJar(string relPath) {
        if (string.IsNullOrEmpty(relPath)) return false;
        string p = relPath.ToLowerInvariant();
        return IsWindowsX64LibraryAllowed(p) && p.Contains("natives-windows") && p.EndsWith(".jar");
    }

    private static void ExtractWindowsNatives(string jarPath, string nativesDir) {
        try {
            if (!File.Exists(jarPath)) return;
            Directory.CreateDirectory(nativesDir);
            using (ZipArchive za = ZipFile.OpenRead(jarPath)) {
                foreach (ZipArchiveEntry entry in za.Entries) {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    if (entry.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase)) continue;
                    string ext = Path.GetExtension(entry.Name).ToLowerInvariant();
                    if (ext != ".dll" && ext != ".so" && ext != ".dylib") continue;
                    string dst = Path.Combine(nativesDir, entry.Name);
                    if (!File.Exists(dst) || new FileInfo(dst).Length != entry.Length) {
                        entry.ExtractToFile(dst, true);
                    }
                }
            }
        } catch { }
    }

    private void DownloadLibrariesAndNatives(string verJson, string libRoot, string nativesDir, Action<string, int> progressCb, int pctStart, int pctEnd) {
        ServicePointManager.DefaultConnectionLimit = 16;
        var toDownload = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // 1. Standard artifacts
        foreach (Match lm in Regex.Matches(verJson, "\"artifact\"\\s*:\\s*\\{[^\\}]*\"path\"\\s*:\\s*\"([^\"]+)\"[^\\}]*\"url\"\\s*:\\s*\"([^\"]+)\"")) {
            string rel = lm.Groups[1].Value;
            if (IsWindowsX64LibraryAllowed(rel)) toDownload[rel] = lm.Groups[2].Value;
        }
        // 2. Legacy Windows native classifiers (1.8.9 / 1.12.2 / 1.16.5 LWJGL DLLs!)
        foreach (Match nm in Regex.Matches(verJson, "\"natives-windows(?:-64)?\"\\s*:\\s*\\{[^\\}]*\"path\"\\s*:\\s*\"([^\"]+)\"[^\\}]*\"url\"\\s*:\\s*\"([^\"]+)\"")) {
            string rel = nm.Groups[1].Value;
            if (IsWindowsX64LibraryAllowed(rel)) toDownload[rel] = nm.Groups[2].Value;
        }

        int total = Math.Max(1, toDownload.Count);
        int done = 0;
        var list = new List<KeyValuePair<string, string>>(toDownload);
        Parallel.ForEach(list, new ParallelOptions { MaxDegreeOfParallelism = 8 }, kv => {
            string dst = Path.Combine(libRoot, kv.Key.Replace('/', '\\'));
            try {
                if (!File.Exists(dst) || new FileInfo(dst).Length == 0) {
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    using (WebClient wc = new WebClient()) {
                        wc.Headers.Add("User-Agent", "AAE-Launcher/6.1");
                        wc.DownloadFile(kv.Value, dst);
                    }
                }
                if (IsWindowsNativeJar(kv.Key)) {
                    ExtractWindowsNatives(dst, nativesDir);
                }
            } catch { }
            int cur = Interlocked.Increment(ref done);
            if (progressCb != null && (cur % 4 == 0 || cur == total)) {
                int pct = pctStart + (int)((pctEnd - pctStart) * (double)cur / total);
                progressCb(string.Format("Kütüphaneler ve Windows natives ({0}/{1})...", cur, total), pct);
            }
        });
    }

    private List<string> GetMissingAssetHashes(string assetsRoot, string assetIndexId) {
        var missing = new List<string>();
        try {
            string idxPath = Path.Combine(assetsRoot, "indexes", assetIndexId + ".json");
            if (!File.Exists(idxPath)) return missing;
            string idxJson = File.ReadAllText(idxPath, Encoding.UTF8);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(idxJson, "\"hash\"\\s*:\\s*\"([a-fA-F0-9]{40})\"")) {
                string h = m.Groups[1].Value.ToLowerInvariant();
                if (!seen.Add(h)) continue;
                string objPath = Path.Combine(assetsRoot, "objects", h.Substring(0, 2), h);
                if (!File.Exists(objPath) || new FileInfo(objPath).Length == 0) {
                    missing.Add(h);
                }
            }
        } catch { }
        return missing;
    }

    private void DownloadAssetsFromIndex(string assetsRoot, string assetIndexId, Action<string, int> progressCb, int pctStart, int pctEnd) {
        var missing = GetMissingAssetHashes(assetsRoot, assetIndexId);
        if (missing.Count == 0) return;

        ServicePointManager.DefaultConnectionLimit = 16;
        string objectsRoot = Path.Combine(assetsRoot, "objects");
        Directory.CreateDirectory(objectsRoot);

        int total = missing.Count;
        int done = 0;
        Parallel.ForEach(missing, new ParallelOptions { MaxDegreeOfParallelism = 12 }, hash => {
            string sub = hash.Substring(0, 2);
            string dir = Path.Combine(objectsRoot, sub);
            string dst = Path.Combine(dir, hash);
            try {
                Directory.CreateDirectory(dir);
                string url = "https://resources.download.minecraft.net/" + sub + "/" + hash;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/6.1");
                    wc.DownloadFile(url, dst);
                }
            } catch { }
            int cur = Interlocked.Increment(ref done);
            if (progressCb != null && (cur % 25 == 0 || cur == total)) {
                int pct = pctStart + (int)((pctEnd - pctStart) * (double)cur / total);
                progressCb(string.Format("Oyun varlıkları (doku, ses, dil) indiriliyor ({0}/{1})...", cur, total), pct);
            }
        });
    }

    private void DownloadSelectedJavaVersion() {
        string verId = selectedListVersionId;
        if (string.IsNullOrEmpty(verId)) return;
        if (verId.StartsWith("AAE-Rust")) {
            SetVerStatus("AAE-Rust-26.3 zaten kurulu ve kullanıma hazır!", 100);
            return;
        }
        if (verId.StartsWith("fabric-", StringComparison.OrdinalIgnoreCase)) {
            SetVerStatus(verId + " zaten kurulu. Temel sürümü onarmak için vanilla sürümü seçip İndir'e tıklayın.", 100);
            return;
        }

        Thread t = new Thread(() => {
            try {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                SetVerStatus("Mojang sürüm listesi alınıyor...", 3);
                string mcRoot = Path.Combine(launcherDataDir, "minecraft");
                string verDir = Path.Combine(mcRoot, "versions", verId);
                string libRoot = Path.Combine(mcRoot, "libraries");
                string assetsRoot = Path.Combine(mcRoot, "assets");
                string nativesDir = Path.Combine(verDir, "natives");
                Directory.CreateDirectory(verDir);
                Directory.CreateDirectory(libRoot);
                Directory.CreateDirectory(nativesDir);
                Directory.CreateDirectory(Path.Combine(assetsRoot, "indexes"));
                Directory.CreateDirectory(Path.Combine(assetsRoot, "objects"));

                string verJson;
                string assetIdxId = null;
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/6.1");
                    string manifest = wc.DownloadString("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json");
                    Match m = Regex.Match(manifest, "\"id\"\\s*:\\s*\"" + Regex.Escape(verId) + "\"[^\\}]*\"url\"\\s*:\\s*\"([^\"]+)\"");
                    if (!m.Success) throw new Exception("Sürüm manifest içinde bulunamadı: " + verId);

                    SetVerStatus(verId + " manifest indiriliyor...", 8);
                    verJson = wc.DownloadString(m.Groups[1].Value);
                    File.WriteAllText(Path.Combine(verDir, verId + ".json"), verJson, Encoding.UTF8);

                    Match mClient = Regex.Match(verJson, "\"client\"\\s*:\\s*\\{[^\\}]*\"url\"\\s*:\\s*\"([^\"]+\\.jar)\"");
                    if (!mClient.Success) throw new Exception("Client JAR URL bulunamadı.");
                    SetVerStatus(verId + ".jar indiriliyor...", 16);
                    wc.DownloadFile(mClient.Groups[1].Value, Path.Combine(verDir, verId + ".jar"));

                    Match mIdx = Regex.Match(verJson, "\"assetIndex\"\\s*:\\s*\\{[^\\}]*\"id\"\\s*:\\s*\"([^\"]+)\"[^\\}]*\"url\"\\s*:\\s*\"([^\"]+)\"");
                    if (mIdx.Success) {
                        assetIdxId = mIdx.Groups[1].Value;
                        wc.DownloadFile(mIdx.Groups[2].Value, Path.Combine(assetsRoot, "indexes", assetIdxId + ".json"));
                    }
                }

                DownloadLibrariesAndNatives(verJson, libRoot, nativesDir, (msg, pct) => SetVerStatus(msg, pct), 20, 52);

                if (!string.IsNullOrEmpty(assetIdxId)) {
                    DownloadAssetsFromIndex(assetsRoot, assetIdxId, (msg, pct) => SetVerStatus(msg, pct), 52, 99);
                }

                SetVerStatus(verId + " eksiksiz kuruldu (kütüphaneler, natives ve tüm ses/doku varlıkları hazır)!", 100);
                Dispatcher.BeginInvoke((Action)(() => { PopulateVersionsList(); RefreshInstalledVersionsDropdown(); }));
            } catch (Exception ex) {
                SetVerStatus("İndirme hatası: " + ex.Message, 0);
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    private void SetVerStatus(string msg, int pct) {
        Dispatcher.BeginInvoke((Action)(() => {
            lblVersionStatus.Text = msg;
            prgVersion.Value = Math.Max(0, Math.Min(100, pct));
        }));
    }

    // =========================================================================
    // VIEW 3: SERVERS & AAE NETBOOST
    // =========================================================================
    private void BuildServersView() {
        viewServers = new Grid { Visibility = Visibility.Collapsed };
        viewServers.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewServers.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewServers.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        viewServers.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewServers.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        StackPanel head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        head.Children.Add(new TextBlock { Text = "SUNUCULAR", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextPrimary });
        head.Children.Add(new TextBlock { Text = "Sunucu pinglerini ölç ve tek tıkla oyuna katıl.", FontSize = 12, Foreground = TextSecondary, Margin = new Thickness(0, 3, 0, 0) });
        Grid.SetRow(head, 0);
        viewServers.Children.Add(head);

        // NetBoost Toggle Banner Card
        Border nbBanner = new Border {
            Background = BrushFrom("#161D38"),
            BorderBrush = BrushFrom("#384B82"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 0, 12)
        };
        Grid nbGrid = new Grid();
        nbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        StackPanel nbText = new StackPanel();
        nbText.Children.Add(new TextBlock { Text = "Ping Düşürücü", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = AccentGold });
        nbText.Children.Add(new TextBlock { Text = "Sunucularda gecikmeyi ve ani takılmaları azaltır.", FontSize = 11.5, Foreground = TextSecondary, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(nbText, 0);
        nbGrid.Children.Add(nbText);

        tglNetBoost = new ToggleButton { IsChecked = true, Style = (Style)themeDict["ToggleSwitchStyle"], VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(tglNetBoost, 1);
        nbGrid.Children.Add(tglNetBoost);

        StackPanel nbWrapper = new StackPanel();
        nbWrapper.Children.Add(nbGrid);

        StackPanel vpRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        vpRow.Children.Add(new TextBlock {
            Text = "Eski Sunucu Uyumluluğu:",
            FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = AccentCyan,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
        });
        cmbViaProxyVer = new ComboBox { Width = 175, Height = 30, Style = (Style)themeDict["ModernComboBox"] };
        foreach (string v in new[] { "Doğrudan (Rust 26.3)", "1.21.4", "1.21.1", "1.20.4", "1.20.1", "1.19.4", "1.18.2", "1.16.5", "1.12.2", "1.8.9" }) {
            cmbViaProxyVer.Items.Add(v);
        }
        cmbViaProxyVer.SelectedIndex = 0;
        vpRow.Children.Add(cmbViaProxyVer);
        nbWrapper.Children.Add(vpRow);

        nbBanner.Child = nbWrapper;
        Grid.SetRow(nbBanner, 1);
        viewServers.Children.Add(nbBanner);

        // Servers Glass List
        Border listCard = new Border {
            Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(10)
        };
        ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        pnlServersList = new StackPanel();
        sv.Content = pnlServersList;
        listCard.Child = sv;
        Grid.SetRow(listCard, 2);
        viewServers.Children.Add(listCard);

        RefreshServerListUI();

        UIElement inviteBar = BuildInviteCodeBar();
        Grid.SetRow(inviteBar, 3);
        viewServers.Children.Add(inviteBar);

        // Action Bar
        StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        Button btnPing = MakeIconActionButton("Canlı Ping Ölç", BgCardAlt, AccentCyan, 155, 38);
        btnPing.Click += (s, e) => MeasureAllServerPings();

        Button btnJoin = MakeIconActionButton("Seçili Sunucuya Katıl", AccentGreen, Brushes.White, 195, 38);
        btnJoin.Margin = new Thickness(10, 0, 0, 0);
        btnJoin.Click += (s, e) => {
            if (string.IsNullOrEmpty(selectedServerIp)) { UpdateStatus("Lütfen listeden bir sunucu seçin."); return; }
            LaunchSelectedVersion(selectedServerIp, tglNetBoost.IsChecked == true);
        };

        Button btnAddSrv = MakeIconActionButton("+ Sunucu Ekle", BrushFrom("#7C3AED"), Brushes.White, 140, 38);
        btnAddSrv.Margin = new Thickness(10, 0, 0, 0);
        btnAddSrv.Click += (s, e) => PromptAddServer();

        actions.Children.Add(btnPing);
        actions.Children.Add(btnJoin);
        actions.Children.Add(btnAddSrv);
        Grid.SetRow(actions, 4);
        viewServers.Children.Add(actions);

        contentHost.Children.Add(viewServers);
    }

    private void RefreshServerListUI() {
        pnlServersList.Children.Clear();
        serverRows.Clear();
        foreach (var s in serverEntries) {
            ServerRowModel m = new ServerRowModel { Name = s.Item1, Ip = s.Item2 };
            Border row = new Border {
                Background = BrushFrom("#0F1526"),
                BorderBrush = BrushFrom("#1F2A46"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 3, 0, 3),
                Cursor = Cursors.Hand
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });

            TextBlock tName = new TextBlock { Text = s.Item1, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center };
            TextBlock tIp = new TextBlock { Text = s.Item2, FontSize = 12, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center };
            TextBlock tPing = new TextBlock { Text = "Ölçülmedi", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center };

            TextBlock tStatus = new TextBlock { Text = "Hazır", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextSecondary };
            Border badge = new Border {
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 3),
                Background = BrushFrom("#1B243E"), BorderBrush = BrushFrom("#2F3D66"), BorderThickness = new Thickness(1),
                Child = tStatus
            };

            Grid.SetColumn(tName, 0);
            Grid.SetColumn(tIp, 1);
            Grid.SetColumn(tPing, 2);
            Grid.SetColumn(badge, 3);
            g.Children.Add(tName);
            g.Children.Add(tIp);
            g.Children.Add(tPing);
            g.Children.Add(badge);

            row.Child = g;
            row.MouseLeftButtonDown += (snd, ev) => SelectServerRow(m.Ip);
            row.MouseEnter += (snd, ev) => { if (selectedServerIp != m.Ip) { row.Background = BrushFrom("#141D35"); row.BorderBrush = BrushFrom("#2F3F6B"); } };
            row.MouseLeave += (snd, ev) => { if (selectedServerIp != m.Ip) { row.Background = BrushFrom("#0F1526"); row.BorderBrush = BrushFrom("#1F2A46"); } };
            m.RowBorder = row;
            m.PingLabel = tPing;
            m.StatusLabel = tStatus;
            m.StatusBadge = badge;
            serverRows.Add(m);
            pnlServersList.Children.Add(row);
        }
        if (serverRows.Count > 0) SelectServerRow(selectedServerIp ?? serverRows[0].Ip);
    }

    private void SelectServerRow(string ip) {
        selectedServerIp = ip;
        foreach (var r in serverRows) {
            bool sel = r.Ip == ip;
            r.RowBorder.Background = sel ? BrushFrom("#1A2342") : BrushFrom("#0F1526");
            r.RowBorder.BorderBrush = sel ? AccentCyan : BrushFrom("#1F2A46");
        }
    }

    private void MeasureAllServerPings() {
        UpdateStatus("Sunucu TCP ping değerleri ölçülüyor...");
        for (int i = 0; i < serverRows.Count; i++) {
            ServerRowModel row = serverRows[i];
            string host = row.Ip;
            int port = 25565;
            if (host.Contains(":")) {
                string[] parts = host.Split(':');
                host = parts[0];
                int.TryParse(parts[1], out port);
            }
            Thread t = new Thread(() => {
                string pingTxt = "Zaman Aşımı";
                string statusTxt = "Kapalı";
                Brush col = AccentRose;
                try {
                    Stopwatch sw = Stopwatch.StartNew();
                    using (TcpClient c = new TcpClient()) {
                        c.NoDelay = true;
                        IAsyncResult ar = c.BeginConnect(host, port, null, null);
                        if (ar.AsyncWaitHandle.WaitOne(2500)) {
                            c.EndConnect(ar);
                            sw.Stop();
                            long ms = sw.ElapsedMilliseconds;
                            pingTxt = ms + " ms";
                            if (ms < 140) { statusTxt = "Mükemmel"; col = AccentGreen; }
                            else if (ms < 220) { statusTxt = "İyi"; col = AccentGold; }
                            else { statusTxt = "Yüksek"; col = AccentRose; }
                        }
                    }
                } catch { }
                Dispatcher.BeginInvoke((Action)(() => {
                    row.PingLabel.Text = pingTxt;
                    row.PingLabel.Foreground = col;
                    row.StatusLabel.Text = statusTxt;
                    row.StatusLabel.Foreground = col;
                    row.StatusBadge.BorderBrush = col;
                }));
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    private void PromptAddServer() {
        ShowModal("Yeni Sunucu Ekle", "Sunucu Adı", "Özel PvP Sunucusu", "Sunucu IP Adresi", "play.ornek.com", (name, ip) => {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(ip)) return;
            serverEntries.Add(Tuple.Create(name.Trim(), ip.Trim()));
            SaveServersDat();
            RefreshServerListUI();
            UpdateStatus("Sunucu eklendi ve servers.dat güncellendi: " + ip.Trim());
        });
    }

    // =========================================================================
    // VIEW 4: WARDROBE (SKIN & CAPE STUDIO)
    // =========================================================================
    private void BuildWardrobeView() {
        viewWardrobe = new Grid { Visibility = Visibility.Collapsed };
        viewWardrobe.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewWardrobe.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        viewWardrobe.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        StackPanel head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(new TextBlock { Text = "SKİN & PELERİN STÜDYOSU", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextPrimary });
        head.Children.Add(new TextBlock { Text = "Karakterini 3D olarak incele, kullanıcı adından skin çek veya kendi PNG dosyanı yükle.", FontSize = 12, Foreground = TextSecondary, Margin = new Thickness(0, 3, 0, 0) });
        Grid.SetRow(head, 0);
        viewWardrobe.Children.Add(head);

        Grid cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left Card: Interactive 3D Spinning Skin & Cape Viewer
        Border card3D = new Border { Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16) };
        StackPanel leftStack = new StackPanel();
        leftStack.Children.Add(new TextBlock { Text = "CANLI 3D KARAKTER & PELERİN ÖNİZLEME", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentCyan, Margin = new Thickness(0, 0, 0, 10) });
        leftStack.Children.Add(Build3DSkinViewerPanel());
        card3D.Child = leftStack;
        Grid.SetColumn(card3D, 0);
        cols.Children.Add(card3D);

        // Right Card: Skin & Cape Controls
        Border cardCtrl = new Border { Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(18) };
        StackPanel ctrlStack = new StackPanel();
        ctrlStack.Children.Add(new TextBlock { Text = "SKİN & PELERİN AYARLARI", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentGold, Margin = new Thickness(0, 0, 0, 12) });

        ctrlStack.Children.Add(new TextBlock { Text = "Oyuncu Adından Skin İndir", FontSize = 11.5, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 6) });
        Grid fetchRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        fetchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fetchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        fetchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });

        txtMojangSkinUser = new TextBox { Text = "BedlessNoob", Height = 34, Style = (Style)themeDict["ModernTextBox"] };
        Button btnFetch = MakeIconActionButton("Skin Çek", BrushFrom("#7C3AED"), Brushes.White, 106, 34);
        btnFetch.Click += (s, e) => FetchSkinFromMojang(txtMojangSkinUser.Text.Trim());
        Grid.SetColumn(txtMojangSkinUser, 0);
        Grid.SetColumn(btnFetch, 2);
        fetchRow.Children.Add(txtMojangSkinUser);
        fetchRow.Children.Add(btnFetch);
        ctrlStack.Children.Add(fetchRow);

        Button btnPickSkin = MakeIconActionButton("Bilgisayardan Skin Seç (.png)", BgCardAlt, TextPrimary, double.NaN, 36);
        btnPickSkin.Margin = new Thickness(0, 0, 0, 10);
        btnPickSkin.Click += (s, e) => PickImageTo(Path.Combine(gameDir, @"skins\PROAAE.png"), "Skin");
        ctrlStack.Children.Add(btnPickSkin);

        // Segmented Slim / Wide Toggle
        Grid segGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        btnModelSlim = MakeIconActionButton("Slim (İnce Kol)", BrushFrom("#1E284D"), AccentCyan, double.NaN, 34);
        btnModelWide = MakeIconActionButton("Wide (Klasik)", BrushFrom("#11172A"), TextSecondary, double.NaN, 34);
        btnModelSlim.Click += (s, e) => SetSkinModel("slim");
        btnModelWide.Click += (s, e) => SetSkinModel("classic");
        Grid.SetColumn(btnModelSlim, 0);
        Grid.SetColumn(btnModelWide, 2);
        segGrid.Children.Add(btnModelSlim);
        segGrid.Children.Add(btnModelWide);
        ctrlStack.Children.Add(segGrid);

        // Cape preview + picker row
        Border capeBox = new Border {
            Height = 92, CornerRadius = new CornerRadius(10),
            Background = BrushFrom("#0A0F1D"), BorderBrush = BrushFrom("#28355C"), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 10)
        };
        imgCapePreview = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(8) };
        RenderOptions.SetBitmapScalingMode(imgCapePreview, BitmapScalingMode.NearestNeighbor);
        capeBox.Child = imgCapePreview;
        ctrlStack.Children.Add(capeBox);

        imgSkinPreview = new Image { Visibility = Visibility.Collapsed };

        Button btnPickCape = MakeIconActionButton("Bilgisayardan Pelerin Seç (.png)", BgCardAlt, TextPrimary, double.NaN, 36);
        btnPickCape.Margin = new Thickness(0, 0, 0, 10);
        btnPickCape.Click += (s, e) => PickImageTo(Path.Combine(gameDir, @"capes\AAE_Cape.png"), "Pelerin");
        ctrlStack.Children.Add(btnPickCape);

        Border noteCard = new Border {
            Background = BrushFrom("#0F1528"), BorderBrush = BrushFrom("#222D4F"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(10)
        };
        noteCard.Child = new TextBlock {
            Text = "Seçtiğin skin ve AAE pelerini karakterine anında uygulanır; 3D önizlemede döndürerek hem önü hem pelerini kontrol edebilirsin.",
            FontSize = 11.2, Foreground = TextSecondary, TextWrapping = TextWrapping.Wrap, LineHeight = 17
        };
        ctrlStack.Children.Add(noteCard);

        cardCtrl.Child = ctrlStack;
        Grid.SetColumn(cardCtrl, 2);
        cols.Children.Add(cardCtrl);

        Grid.SetRow(cols, 1);
        viewWardrobe.Children.Add(cols);

        lblWardrobeStatus = new TextBlock { Text = "Hazır.", FontSize = 11.5, Foreground = AccentGreen, Margin = new Thickness(2, 12, 0, 0) };
        Grid.SetRow(lblWardrobeStatus, 2);
        viewWardrobe.Children.Add(lblWardrobeStatus);

        DetectAndApplySkinModel(Path.Combine(gameDir, @"skins\PROAAE.png"), null);
        contentHost.Children.Add(viewWardrobe);
    }

    private void DetectAndApplySkinModel(string skinPath, string explicitModel) {
        string detected = explicitModel;
        if (string.IsNullOrEmpty(detected)) {
            detected = "classic";
            try {
                if (File.Exists(skinPath)) {
                    byte[] bytes = File.ReadAllBytes(skinPath);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(ms)) {
                        if (bmp.Width >= 64 && bmp.Height >= 64) {
                            System.Drawing.Color px = bmp.GetPixel(54, 20);
                            detected = (px.A == 0) ? "slim" : "classic";
                        }
                    }
                }
            } catch { }
        }
        SetSkinModel(detected);
    }

    private void SetSkinModel(string model) {
        skinModel = model;
        bool isSlim = model == "slim";
        btnModelSlim.Background = isSlim ? BrushFrom("#222C54") : BrushFrom("#101628");
        btnModelSlim.BorderBrush = isSlim ? AccentCyan : BorderSubtle;
        btnModelSlim.Foreground = isSlim ? AccentCyan : TextSecondary;

        btnModelWide.Background = !isSlim ? BrushFrom("#222C54") : BrushFrom("#101628");
        btnModelWide.BorderBrush = !isSlim ? AccentCyan : BorderSubtle;
        btnModelWide.Foreground = !isSlim ? AccentCyan : TextSecondary;
        Rebuild3DCharacterMesh();
    }

    private void RefreshWardrobePreviews() {
        LoadImageSafe(imgSkinPreview, Path.Combine(gameDir, @"skins\PROAAE.png"));
        LoadImageSafe(imgCapePreview, Path.Combine(gameDir, @"capes\AAE_Cape.png"));
        Rebuild3DCharacterMesh();
    }

    private void LoadImageSafe(Image target, string path) {
        try {
            if (File.Exists(path)) {
                byte[] data = File.ReadAllBytes(path);
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = new MemoryStream(data);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                target.Source = bmp;
            }
        } catch { }
    }

    private void PickImageTo(string targetPath, string label) {
        OpenFileDialog ofd = new OpenFileDialog { Filter = "PNG Dosyası (*.png)|*.png", Title = label + " PNG Seç" };
        if (ofd.ShowDialog() == true) {
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
            File.Copy(ofd.FileName, targetPath, true);
            if (label == "Skin") DetectAndApplySkinModel(targetPath, null);
            RefreshWardrobePreviews();
            lblWardrobeStatus.Text = label + " başarıyla güncellendi! (" + (label == "Skin" ? "Model: " + skinModel : "Aktif") + ")";
        }
    }

    private void FetchSkinFromMojang(string username) {
        if (string.IsNullOrWhiteSpace(username)) return;
        lblWardrobeStatus.Text = username + " skini Mojang'dan indiriliyor...";
        Thread t = new Thread(() => {
            try {
                using (WebClient wc = new WebClient()) {
                    wc.Headers.Add("User-Agent", "AAE-Launcher/6.2");
                    string prof1 = wc.DownloadString("https://api.mojang.com/users/profiles/minecraft/" + Uri.EscapeDataString(username));
                    Match mId = Regex.Match(prof1, "\"id\"\\s*:\\s*\"([a-fA-F0-9]+)\"");
                    if (!mId.Success) throw new Exception("Oyuncu bulunamadı.");
                    string sess = wc.DownloadString("https://sessionserver.mojang.com/session/minecraft/profile/" + mId.Groups[1].Value);
                    Match mVal = Regex.Match(sess, "\"value\"\\s*:\\s*\"([^\"]+)\"");
                    if (!mVal.Success) throw new Exception("Skin verisi alınamadı.");
                    string decoded = Encoding.UTF8.GetString(Convert.FromBase64String(mVal.Groups[1].Value));
                    Match mUrl = Regex.Match(decoded, "\"SKIN\"\\s*:\\s*\\{[^\\}]*\"url\"\\s*:\\s*\"([^\"]+)\"");
                    if (!mUrl.Success) throw new Exception("Skin URL bulunamadı.");
                    string mojangModel = decoded.IndexOf("\"model\":\"slim\"", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         decoded.IndexOf("\"model\": \"slim\"", StringComparison.OrdinalIgnoreCase) >= 0 ? "slim" : null;
                    string dst = Path.Combine(gameDir, @"skins\PROAAE.png");
                    wc.DownloadFile(mUrl.Groups[1].Value, dst);
                    Dispatcher.BeginInvoke((Action)(() => {
                        DetectAndApplySkinModel(dst, mojangModel);
                        RefreshWardrobePreviews();
                        lblWardrobeStatus.Text = username + " skini başarıyla indirildi ve aktif edildi! (Model: " + skinModel + ")";
                    }));
                }
            } catch (Exception ex) {
                Dispatcher.BeginInvoke((Action)(() => lblWardrobeStatus.Text = "Skin indirilemedi: " + ex.Message));
            }
        });
        t.IsBackground = true;
        t.Start();
    }

    // =========================================================================
    // VIEW 5: REAL SETTINGS & OPTIMIZER
    // =========================================================================
    private void BuildSettingsView() {
        viewSettings = new Grid { Visibility = Visibility.Collapsed };
        viewSettings.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewSettings.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        viewSettings.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        viewSettings.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        StackPanel head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        head.Children.Add(new TextBlock { Text = "AYARLAR", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextPrimary });
        Grid.SetRow(head, 0);
        viewSettings.Children.Add(head);

        // Presets Bar
        DockPanel presetsBar = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        StackPanel leftPresets = new StackPanel { Orientation = Orientation.Horizontal };
        Button pUltra = MakeIconActionButton("Yüksek FPS", BrushFrom("#7C3AED"), Brushes.White, 140, 34);
        pUltra.Click += (s, e) => ApplyPreset("ultra");
        Button pBal = MakeIconActionButton("Dengeli", BgCardAlt, TextPrimary, 120, 34);
        pBal.Margin = new Thickness(8, 0, 0, 0);
        pBal.Click += (s, e) => ApplyPreset("balanced");
        leftPresets.Children.Add(pUltra);
        leftPresets.Children.Add(pBal);
        DockPanel.SetDock(leftPresets, Dock.Left);
        presetsBar.Children.Add(leftPresets);

        Button pSave = MakeIconActionButton("Kaydet", AccentGreen, Brushes.White, 135, 34);
        pSave.HorizontalAlignment = HorizontalAlignment.Right;
        pSave.Click += (s, e) => SaveRealSettingsFromUI();
        DockPanel.SetDock(pSave, Dock.Right);
        presetsBar.Children.Add(pSave);

        Grid.SetRow(presetsBar, 1);
        viewSettings.Children.Add(presetsBar);

        // Two Glass Cards
        Grid cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left Card: Graphics & Engine
        Border gCard = new Border { Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16) };
        ScrollViewer gScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        StackPanel gStack = new StackPanel();
        gStack.Children.Add(new TextBlock { Text = "GRAFİK, FPS KİLİDİ, RAM & DÜNYA KAYDI", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentGold, Margin = new Thickness(0, 0, 0, 12) });

        cmbPresentMode = AddSettingCombo(gStack, "FPS / Ekran Hz Kilidi", new[] { "Sınırsız FPS (Hz Kilidi Yok)", "Dengeli (Yırtılmasız)", "Otomatik", "VSync (Ekran Hz Sabit)" });
        cmbRenderDist = AddSettingCombo(gStack, "Görüş Mesafesi (Chunk)", new[] { "4", "6", "8", "10", "12", "16" });
        cmbSimDist = AddSettingCombo(gStack, "Canlılık / Simülasyon Mesafesi", new[] { "4", "5", "6", "8", "10" });
        cmbWorkers = AddSettingCombo(gStack, "İşlemci Chunk İşçi Sayısı", new[] { "1", "2", "3", "4" });
        cmbJavaRam = AddSettingCombo(gStack, "Java Sürümleri RAM Limiti", new[] { "2 GB", "3 GB", "4 GB", "6 GB", "8 GB" });

        cbGpuCull = AddSettingToggle(gStack, "Görünmeyen Yüzeyleri Eleme (Ekstra FPS)");
        cbShadowCache = AddSettingToggle(gStack, "Gölge Önbelleği (Ani Takılmaları Azaltır)");
        cbFastSave = AddSettingToggle(gStack, "Hızlı Dünya Kaydetme (Bekletmeden Kayıt)");
        cbPregen = AddSettingToggle(gStack, "Dünya Ön Hazırlama (Hızlı Açılış)");
        cb3dLayers = AddSettingToggle(gStack, "3 Boyutlu Skin Katmanları (Zırhlardan taşma yapmaması için kapalı önerilir)");
        cb3dLayers.IsChecked = false;

        gScroll.Content = gStack;
        gCard.Child = gScroll;
        Grid.SetColumn(gCard, 0);
        cols.Children.Add(gCard);

        // Right Card: PvP HUD & Extras
        Border eCard = new Border { Background = BgCard, BorderBrush = BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(16) };
        ScrollViewer eScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        StackPanel eStack = new StackPanel();
        eStack.Children.Add(new TextBlock { Text = "OYUN İÇİ GÖSTERGELER & PVP EKSTRALARI", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentCyan, Margin = new Thickness(0, 0, 0, 12) });

        cbFullbright = AddSettingToggle(eStack, "Karanlıkta Net Görüş (Mağaralar Aydınlık)");
        cbZoom = AddSettingToggle(eStack, "Uzağı Yakınlaştırma (C Tuşu ile Zoom)");
        cbFps = AddSettingToggle(eStack, "FPS Göstergesi (Ekran Sol Üst)");
        cbPing = AddSettingToggle(eStack, "Canlı Sunucu Ping Göstergesi");
        cbKeys = AddSettingToggle(eStack, "Basılan Tuş Göstergesi (WASD)");
        cbCps = AddSettingToggle(eStack, "Saniyedeki Tıklama Sayacı (CPS)");
        cbArmour = AddSettingToggle(eStack, "Zırh Dayanıklılık Yüzdesi");
        cbLowFire = AddSettingToggle(eStack, "Alçak Ateş Efekti (PvP Görüşü)");
        cbClearWater = AddSettingToggle(eStack, "Berrak Su Altı Görüşü");
        cbMouseTweaks = AddSettingToggle(eStack, "Hızlı Envanter Fare Kontrolleri");
        cbDiscordRpc = AddSettingToggle(eStack, "Discord'da Oynuyor Durumu Göster");
        cbDiscordRpc.Click += (s, e) => {
            enableDiscordRpc = (cbDiscordRpc.IsChecked == true);
            SaveV4Preferences();
        };

        eScroll.Content = eStack;
        eCard.Child = eScroll;
        Grid.SetColumn(eCard, 2);
        cols.Children.Add(eCard);

        Grid.SetRow(cols, 2);
        viewSettings.Children.Add(cols);

        lblSettingsStatus = new TextBlock { Text = "Tüm değişiklikler doğrudan oyun yapılandırma dosyalarına yazılır.", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(2, 10, 0, 0) };
        Grid.SetRow(lblSettingsStatus, 3);
        viewSettings.Children.Add(lblSettingsStatus);

        contentHost.Children.Add(viewSettings);
    }

    private ComboBox AddSettingCombo(StackPanel parent, string label, string[] items) {
        Grid row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(195) });

        row.Children.Add(new TextBlock { Text = label, FontSize = 12, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center });
        ComboBox cb = new ComboBox { Height = 30, Style = (Style)themeDict["ModernComboBox"] };
        foreach (string it in items) cb.Items.Add(it);
        Grid.SetColumn(cb, 1);
        row.Children.Add(cb);
        parent.Children.Add(row);
        return cb;
    }

    private ToggleButton AddSettingToggle(StackPanel parent, string label) {
        Grid row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        row.Children.Add(new TextBlock { Text = label, FontSize = 12.2, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) });
        ToggleButton tb = new ToggleButton { IsChecked = true, Style = (Style)themeDict["ToggleSwitchStyle"], VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(tb, 1);
        row.Children.Add(tb);
        parent.Children.Add(row);
        return tb;
    }

    private void ApplyPreset(string mode) {
        if (mode == "ultra") {
            SelectCombo(cmbPresentMode, PresentModeToTurkish("immediate"));
            SelectCombo(cmbRenderDist, "6");
            SelectCombo(cmbSimDist, "5");
            SelectCombo(cmbWorkers, "2");
            cbGpuCull.IsChecked = true; cbShadowCache.IsChecked = true; cbFastSave.IsChecked = true; cb3dLayers.IsChecked = false;
            cbFullbright.IsChecked = true; cbZoom.IsChecked = true; cbFps.IsChecked = true; cbPing.IsChecked = true;
            cbLowFire.IsChecked = true; cbClearWater.IsChecked = true;
        } else {
            SelectCombo(cmbPresentMode, PresentModeToTurkish("mailbox"));
            SelectCombo(cmbRenderDist, "10");
            SelectCombo(cmbSimDist, "8");
            SelectCombo(cmbWorkers, "2");
            cbGpuCull.IsChecked = true; cbShadowCache.IsChecked = true; cbFastSave.IsChecked = true; cb3dLayers.IsChecked = false;
        }
        SaveRealSettingsFromUI();
    }

    // =========================================================================
    // IN-WINDOW FROSTED MODAL DIALOG (Replaces ugly native dialogs)
    // =========================================================================
    private void BuildModalOverlay() {
        Border box = new Border {
            Width = 400, Background = BrushFrom("#141C33"),
            BorderBrush = BrushFrom("#3D5088"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(22),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 28, ShadowDepth = 6, Opacity = 0.7 }
        };
        StackPanel sp = new StackPanel();
        modalTitle = new TextBlock { FontSize = 16, FontWeight = FontWeights.Bold, Foreground = TextPrimary, Margin = new Thickness(0, 0, 0, 12) };
        sp.Children.Add(modalTitle);

        modalPrompt = new TextBlock { FontSize = 11.5, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 5) };
        sp.Children.Add(modalPrompt);
        modalInput1 = new TextBox { Height = 36, Style = (Style)themeDict["ModernTextBox"], Margin = new Thickness(0, 0, 0, 12) };
        sp.Children.Add(modalInput1);

        modalField2Panel = new StackPanel { Visibility = Visibility.Collapsed };
        modalPrompt2 = new TextBlock { FontSize = 11.5, Foreground = TextSecondary, Margin = new Thickness(0, 0, 0, 5) };
        modalInput2 = new TextBox { Height = 36, Style = (Style)themeDict["ModernTextBox"], Margin = new Thickness(0, 0, 0, 14) };
        modalField2Panel.Children.Add(modalPrompt2);
        modalField2Panel.Children.Add(modalInput2);
        sp.Children.Add(modalField2Panel);

        StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        Button btnCancel = MakeIconActionButton("İptal", BgCardAlt, TextSecondary, 88, 34);
        btnCancel.Click += (s, e) => { modalOverlay.Visibility = Visibility.Collapsed; };
        Button btnOk = MakeIconActionButton("Kaydet", AccentGreen, Brushes.White, 96, 34);
        btnOk.Margin = new Thickness(8, 0, 0, 0);
        btnOk.Click += (s, e) => {
            modalOverlay.Visibility = Visibility.Collapsed;
            if (modalCallback != null) modalCallback(modalInput1.Text, modalInput2.Text);
        };
        btns.Children.Add(btnCancel);
        btns.Children.Add(btnOk);
        sp.Children.Add(btns);

        box.Child = sp;
        modalOverlay.Children.Add(box);
    }

    private void ShowModal(string title, string p1, string d1, string p2, string d2, Action<string, string> onOk) {
        modalTitle.Text = title;
        modalPrompt.Text = p1;
        modalInput1.Text = d1 ?? "";
        if (!string.IsNullOrEmpty(p2)) {
            modalField2Panel.Visibility = Visibility.Visible;
            modalPrompt2.Text = p2;
            modalInput2.Text = d2 ?? "";
        } else {
            modalField2Panel.Visibility = Visibility.Collapsed;
            modalInput2.Text = "";
        }
        modalCallback = onOk;
        modalOverlay.Visibility = Visibility.Visible;
        modalInput1.Focus();
        modalInput1.SelectAll();
    }

    // =========================================================================
    // REAL FILE READ/WRITE FOR CONFIGS
    // =========================================================================
    private Dictionary<string, string> ReadKvFile(string path) {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return map;
        foreach (string line in File.ReadAllLines(path)) {
            int idx = line.IndexOf(':');
            if (idx > 0) map[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
        }
        return map;
    }

    private void WriteKvUpdates(string path, Dictionary<string, string> updates) {
        List<string> lines = File.Exists(path) ? new List<string>(File.ReadAllLines(path)) : new List<string>();
        HashSet<string> written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < lines.Count; i++) {
            int idx = lines[i].IndexOf(':');
            if (idx > 0) {
                string k = lines[i].Substring(0, idx).Trim();
                if (updates.ContainsKey(k)) {
                    lines[i] = k + ":" + updates[k];
                    written.Add(k);
                }
            }
        }
        foreach (var kv in updates) {
            if (!written.Contains(kv.Key)) lines.Add(kv.Key + ":" + kv.Value);
        }
        File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
    }

    private void LoadRealSettingsIntoUI() {
        var gfx = ReadKvFile(Path.Combine(gameDir, "horizon-graphics.txt"));
        var ext = ReadKvFile(Path.Combine(gameDir, "horizon-extras.txt"));
        var opt = ReadKvFile(Path.Combine(gameDir, "options.txt"));

        SelectCombo(cmbPresentMode, PresentModeToTurkish(gfx.ContainsKey("presentMode") ? gfx["presentMode"] : "immediate"));
        SelectCombo(cmbRenderDist, opt.ContainsKey("renderDistance") ? opt["renderDistance"] : "6");
        SelectCombo(cmbSimDist, opt.ContainsKey("simulationDistance") ? opt["simulationDistance"] : "5");
        SelectCombo(cmbWorkers, gfx.ContainsKey("workers") ? gfx["workers"] : "2");
        if (cmbJavaRam != null) SelectCombo(cmbJavaRam, javaRamGb + " GB");

        cbGpuCull.IsChecked = GetBool(gfx, "gpuCulling", true);
        cbShadowCache.IsChecked = GetBool(gfx, "shadowCache", true);
        cbFastSave.IsChecked = !GetBool(opt, "syncChunkWrites", false);
        cbPregen.IsChecked = GetBool(ext, "pregen", true);
        cb3dLayers.IsChecked = GetBool(ext, "threeDSkinLayers", false);

        cbFullbright.IsChecked = GetBool(ext, "fullbright", true);
        cbZoom.IsChecked = GetBool(ext, "zoom", true);
        cbFps.IsChecked = GetBool(ext, "hudFps", true);
        cbPing.IsChecked = GetBool(ext, "hudPing", true);
        cbKeys.IsChecked = GetBool(ext, "hudKeys", true);
        cbCps.IsChecked = GetBool(ext, "hudCps", true);
        cbArmour.IsChecked = GetBool(ext, "hudArmour", true);
        cbLowFire.IsChecked = ext.ContainsKey("lowFire") && ext["lowFire"] != "0";
        cbClearWater.IsChecked = GetBool(ext, "clearWater", true);
        cbMouseTweaks.IsChecked = GetBool(ext, "mouseTweaks", true);
    }

    private void SaveRealSettingsFromUI() {
        try {
            string pMode = TurkishToPresentMode(cmbPresentMode.SelectedItem != null ? cmbPresentMode.SelectedItem.ToString() : "Sınırsız FPS (Hz Kilidi Yok)");
            if (cmbJavaRam != null && cmbJavaRam.SelectedItem != null) {
                int parsedRam;
                if (int.TryParse(cmbJavaRam.SelectedItem.ToString().Replace(" GB", "").Trim(), out parsedRam)) {
                    javaRamGb = parsedRam;
                    SaveV4Preferences();
                }
            }
            WriteKvUpdates(Path.Combine(gameDir, "horizon-graphics.txt"), new Dictionary<string, string> {
                { "preset", "custom" },
                { "presentMode", pMode },
                { "workers", cmbWorkers.SelectedItem != null ? cmbWorkers.SelectedItem.ToString() : "2" },
                { "gpuCulling", cbGpuCull.IsChecked == true ? "true" : "false" },
                { "shadowCache", cbShadowCache.IsChecked == true ? "true" : "false" },
                { "caveCulling", "true" },
                { "chunkUpdates", "1" },
                { "uploadBudgetKiB", "8192" },
                { "framePacing", "efficient" }
            });

            WriteKvUpdates(Path.Combine(gameDir, "horizon-extras.txt"), new Dictionary<string, string> {
                { "pregen", cbPregen.IsChecked == true ? "true" : "false" },
                { "fullbright", cbFullbright.IsChecked == true ? "true" : "false" },
                { "zoom", cbZoom.IsChecked == true ? "true" : "false" },
                { "zoomKey", "key.keyboard.c" },
                { "fps", cbFps.IsChecked == true ? "true" : "false" },
                { "hudFps", cbFps.IsChecked == true ? "true" : "false" },
                { "hudPing", cbPing.IsChecked == true ? "true" : "false" },
                { "keystrokes", cbKeys.IsChecked == true ? "true" : "false" },
                { "hudKeys", cbKeys.IsChecked == true ? "true" : "false" },
                { "hudCps", cbCps.IsChecked == true ? "true" : "false" },
                { "keystrokesCps", cbCps.IsChecked == true ? "true" : "false" },
                { "hudArmour", cbArmour.IsChecked == true ? "true" : "false" },
                { "hudArmourPercent", cbArmour.IsChecked == true ? "true" : "false" },
                { "lowFire", cbLowFire.IsChecked == true ? "25" : "0" },
                { "clearWater", cbClearWater.IsChecked == true ? "true" : "false" },
                { "mouseTweaks", cbMouseTweaks.IsChecked == true ? "true" : "false" },
                { "threeDSkinLayers", cb3dLayers.IsChecked == true ? "true" : "false" },
                { "discordPresence", "false" },
                { "horizonMarks", "false" }
            });

            WriteKvUpdates(Path.Combine(gameDir, "options.txt"), new Dictionary<string, string> {
                { "renderDistance", cmbRenderDist.SelectedItem != null ? cmbRenderDist.SelectedItem.ToString() : "6" },
                { "simulationDistance", cmbSimDist.SelectedItem != null ? cmbSimDist.SelectedItem.ToString() : "5" },
                { "enableVsync", pMode == "fifo" ? "true" : "false" },
                { "syncChunkWrites", cbFastSave.IsChecked == true ? "false" : "true" },
                { "pauseOnLostFocus", "false" },
                { "chunkSectionFadeInTime", "0.0" },
                { "gamma", cbFullbright.IsChecked == true ? "16.0" : "1.0" },
                { "maxFps", "260" }
            });

            lblSettingsStatus.Foreground = AccentGreen;
            lblSettingsStatus.Text = "Ayarlar kaydedildi: grafik, PvP HUD ve oyun yapılandırması güncellendi!";
            UpdateStatus("Tüm oyun ve performans ayarları diske kaydedildi.");
        } catch (Exception ex) {
            MessageBox.Show("Ayarlar kaydedilemedi: " + ex.Message, "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static bool GetBool(Dictionary<string, string> d, string k, bool def) {
        if (!d.ContainsKey(k)) return def;
        return d[k].Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    private static void SelectCombo(ComboBox cb, string val) {
        int idx = cb.Items.IndexOf(val);
        cb.SelectedIndex = idx >= 0 ? idx : 0;
    }

    // =========================================================================
    // ACCOUNTS MANAGEMENT
    // =========================================================================
    private void LoadAccounts() {
        offlineAccounts.Clear();
        if (File.Exists(accountsPath)) {
            try {
                string json = File.ReadAllText(accountsPath);
                Match mSel = Regex.Match(json, "\"offline_selected\"\\s*:\\s*\"([^\"]+)\"");
                if (mSel.Success) selectedAccount = mSel.Groups[1].Value;
                Match mArr = Regex.Match(json, "\"offline\"\\s*:\\s*\\[([^\\]]*)\\]");
                if (mArr.Success) {
                    foreach (Match nm in Regex.Matches(mArr.Groups[1].Value, "\"([^\"]+)\"")) {
                        string n = nm.Groups[1].Value.Trim();
                        if (!string.IsNullOrEmpty(n) && !offlineAccounts.Contains(n)) offlineAccounts.Add(n);
                    }
                }
            } catch { }
        }
        if (offlineAccounts.Count == 0) offlineAccounts.Add("PROAAE");
        if (!offlineAccounts.Contains(selectedAccount)) selectedAccount = offlineAccounts[0];
    }

    private void SaveAccounts() {
        try {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"accounts\": [],");
            sb.AppendLine("  \"selected\": null,");
            sb.Append("  \"offline\": [");
            for (int i = 0; i < offlineAccounts.Count; i++) {
                if (i > 0) sb.Append(", ");
                sb.Append("\"" + offlineAccounts[i].Replace("\"", "") + "\"");
            }
            sb.AppendLine("],");
            sb.AppendLine("  \"offline_selected\": \"" + selectedAccount.Replace("\"", "") + "\"");
            sb.AppendLine("}");
            File.WriteAllText(accountsPath, sb.ToString(), Encoding.UTF8);
        } catch { }
    }

    private void RefreshAccountsCombo() {
        if (cmbAccounts == null) return;
        cmbAccounts.Items.Clear();
        foreach (string a in offlineAccounts) cmbAccounts.Items.Add(a);
        int idx = cmbAccounts.Items.IndexOf(selectedAccount);
        cmbAccounts.SelectedIndex = idx >= 0 ? idx : 0;
        UpdateAccountBadges();
    }

    private void UpdateAccountBadges() {
        if (lblAccountInitial != null && !string.IsNullOrEmpty(selectedAccount)) {
            lblAccountInitial.Text = selectedAccount.Substring(0, 1).ToUpperInvariant();
        }
        if (lblStatAccount != null) lblStatAccount.Text = selectedAccount;
    }

    private void PromptAddAccount() {
        ShowModal("Yeni Çevrimdışı Hesap", "Minecraft kullanıcı adınızı girin (3-16 karakter):", "", null, null, (raw, _) => {
            if (string.IsNullOrWhiteSpace(raw)) return;
            string name = Regex.Replace(raw.Trim(), @"[^a-zA-Z0-9_]", "");
            if (name.Length < 3 || name.Length > 16) {
                UpdateStatus("Kullanıcı adı 3-16 karakter (harf, rakam, _) olmalıdır.");
                return;
            }
            if (!offlineAccounts.Contains(name)) offlineAccounts.Add(name);
            selectedAccount = name;
            SaveAccounts();
            RefreshAccountsCombo();
            UpdateStatus("Yeni hesap eklendi: " + name);
        });
    }

    private void DeleteSelectedAccount() {
        if (offlineAccounts.Count <= 1) {
            UpdateStatus("En az bir çevrimdışı hesap kalmalıdır.");
            return;
        }
        offlineAccounts.Remove(selectedAccount);
        selectedAccount = offlineAccounts[0];
        SaveAccounts();
        RefreshAccountsCombo();
        UpdateStatus("Hesap silindi. Aktif hesap: " + selectedAccount);
    }

    // =========================================================================
    // LAUNCH ENGINE (RUST ENGINE OR JAVA EDITION — ZERO CMD/POWERSHELL)
    // =========================================================================
    private string ResolveSelectedRustVersion() {
        if (File.Exists(settingsPath)) {
            try {
                Match m = Regex.Match(File.ReadAllText(settingsPath), "\"selected\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) {
                    string ver = m.Groups[1].Value;
                    if (File.Exists(Path.Combine(launcherDataDir, "versions", ver, "horizon-client.exe"))) return ver;
                }
            } catch { }
        }
        string vDir = Path.Combine(launcherDataDir, "versions");
        if (Directory.Exists(vDir)) {
            foreach (string d in Directory.GetDirectories(vDir)) {
                if (File.Exists(Path.Combine(d, "horizon-client.exe"))) return Path.GetFileName(d);
            }
        }
        return null;
    }

    private string ResolveResourcesDir(string versionDir) {
        string localClientDir = Path.Combine(versionDir, @".local\horizon-client");
        if (Directory.Exists(localClientDir)) {
            foreach (string d in Directory.GetDirectories(localClientDir)) {
                if (File.Exists(Path.Combine(d, "horizon-data.bin")) || Directory.Exists(Path.Combine(d, "assets"))) return d;
            }
        }
        return null;
    }

    private void LaunchSelectedVersion(string serverAddress, bool useNetBoost) {
        if (selectedVersionId.StartsWith("AAE-Rust")) {
            LaunchRustEngine(serverAddress, useNetBoost);
        } else {
            LaunchJavaEdition(selectedVersionId, serverAddress, useNetBoost);
        }
    }

    private void LaunchRustEngine(string serverAddress, bool useNetBoost) {
        try {
            string rustVer = ResolveSelectedRustVersion();
            if (string.IsNullOrEmpty(rustVer)) {
                MessageBox.Show("AAE Rust 26.3 motoru bulunamadı! Lütfen kurulumu kontrol edin.", "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            string verDir = Path.Combine(launcherDataDir, "versions", rustVer);
            string exePath = Path.Combine(verDir, "horizon-client.exe");
            string resDir = ResolveResourcesDir(verDir);
            if (string.IsNullOrEmpty(resDir)) {
                MessageBox.Show("Oyun kaynakları eksik!", "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            string targetServerArg = "";
            if (!string.IsNullOrWhiteSpace(serverAddress)) {
                string connectTarget = serverAddress.Trim();
                string host = connectTarget;
                int port = 25565;
                if (host.Contains(":")) {
                    string[] parts = host.Split(':');
                    host = parts[0];
                    int.TryParse(parts[1], out port);
                }

                string vpVer = GetSelectedViaProxyVersion();
                if (!vpVer.StartsWith("Doğrudan")) {
                    string vpLocal = EnsureAndStartViaProxy(host, port, vpVer);
                    if (string.IsNullOrEmpty(vpLocal)) return;
                    connectTarget = vpLocal;
                    UpdateStatus("ViaProxy (" + vpVer + ") aktif -> " + host + ":" + port);
                } else if (useNetBoost) {
                    if (activeTunnel != null) { activeTunnel.Dispose(); activeTunnel = null; }
                    activeTunnel = new NetBoostTunnel(host, port);
                    connectTarget = "127.0.0.1:" + activeTunnel.LocalPort;
                    UpdateStatus("AAE NetBoost aktif (TCP_NODELAY tüneli -> " + host + ":" + port + ")");
                }
                targetServerArg = " --server \"" + connectTarget + "\"";
            }

            string args = "--resources \"" + resDir + "\" --game-dir \"" + gameDir + "\" --name \"" + selectedAccount + "\" --pregen" + targetServerArg;
            ProcessStartInfo psi = new ProcessStartInfo {
                FileName = exePath,
                Arguments = args,
                WorkingDirectory = gameDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            string skinPath = Path.Combine(gameDir, @"skins\PROAAE.png");
            string capePath = Path.Combine(gameDir, @"capes\AAE_Cape.png");
            if (File.Exists(skinPath)) psi.EnvironmentVariables["HORIZON_OFFLINE_SKIN"] = skinPath;
            if (File.Exists(capePath)) psi.EnvironmentVariables["HORIZON_OFFLINE_CAPE"] = capePath;
            psi.EnvironmentVariables["HORIZON_OFFLINE_SKIN_MODEL"] = skinModel;

            Process gameProc = Process.Start(psi);
            if (gameProc != null) {
                try { gameProc.PriorityClass = ProcessPriorityClass.High; } catch { }
                if (enableMouseLock) {
                    string mouseLockExe = Path.Combine(baseDir, "aae-mouse-lock.exe");
                    if (File.Exists(mouseLockExe)) {
                        Process.Start(new ProcessStartInfo {
                            FileName = mouseLockExe,
                            Arguments = "--pid " + gameProc.Id,
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            WindowStyle = ProcessWindowStyle.Hidden
                        });
                    }
                }
                UpdateStatus("AAE Rust 26.3 başlatıldı (Oyuncu: " + selectedAccount + ", Öncelik: Yüksek).");
                TrySendDiscordRpcAsync("AAE Minecraft 26.3");
                EnforceGameWindowTitleAsync(gameProc);
                TrackGameSession(gameProc, "AAE Rust 26.3");
                AttachCrashHelper(gameProc, selectedAccount);
                WindowState = WindowState.Minimized;
            }
        } catch (Exception ex) {
            MessageBox.Show("Oyun başlatılamadı: " + ex.Message, "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void EnforceGameWindowTitleAsync(Process gameProc) {
        if (gameProc == null) return;
        int targetPid = gameProc.Id;
        Thread t = new Thread(() => {
            try {
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 20000) {
                    try {
                        if (gameProc.HasExited) break;
                    } catch { break; }
                    EnumWindows((hWnd, lParam) => {
                        uint pid = 0;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (pid == (uint)targetPid) {
                            StringBuilder sb = new StringBuilder(256);
                            GetWindowTextW(hWnd, sb, sb.Capacity);
                            string title = sb.ToString().Trim();
                            if (string.IsNullOrEmpty(title) ||
                                title.IndexOf("horizon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                title.IndexOf("aae pro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                title.Equals("Minecraft", StringComparison.OrdinalIgnoreCase)) {
                                SetWindowTextW(hWnd, "AAE Launcher Edition");
                            }
                        }
                        return true;
                    }, IntPtr.Zero);
                    Thread.Sleep(150);
                }
            } catch { }
        }) { IsBackground = true };
        t.Start();
    }

    private string FindJavaExecutable() {
        string rtDir = Path.Combine(launcherDataDir, @"minecraft\runtime");
        if (Directory.Exists(rtDir)) {
            foreach (string f in Directory.GetFiles(rtDir, "javaw.exe", SearchOption.AllDirectories)) return f;
        }
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string p in pathEnv.Split(';')) {
            if (string.IsNullOrWhiteSpace(p)) continue;
            string cand = Path.Combine(p.Trim(), "javaw.exe");
            if (File.Exists(cand)) return cand;
        }
        return null;
    }

    private void LaunchJavaEdition(string verId, string serverAddress, bool useNetBoost) {
        try {
            string mcRoot = Path.Combine(launcherDataDir, "minecraft");
            string verDir = Path.Combine(mcRoot, "versions", verId);
            string jarPath = Path.Combine(verDir, verId + ".jar");
            string jsonPath = Path.Combine(verDir, verId + ".json");
            if (!File.Exists(jarPath) || !File.Exists(jsonPath)) {
                MessageBox.Show(verId + " henüz indirilmemiş. Sürümler sekmesinden 'Seçili Sürümü İndir' düğmesine tıklayın.", "AAE Launcher");
                SwitchView("versions");
                return;
            }
            int reqJava = GetRequiredJavaMajor(verId);
            string javaExe = FindJavaForMajor(reqJava);
            if (string.IsNullOrEmpty(javaExe)) {
                UpdateStatus("Bu bilgisayarda Java " + reqJava + " bulunamadı; resmi Adoptium Java " + reqJava + " otomatik indiriliyor...");
                Task.Run(() => {
                    string downloaded = EnsureOfficialJavaBlocking(reqJava, m => Dispatcher.BeginInvoke((Action)(() => UpdateStatus(m))));
                    Dispatcher.BeginInvoke((Action)(() => {
                        if (!string.IsNullOrEmpty(downloaded)) LaunchJavaEdition(verId, serverAddress, useNetBoost);
                        else MessageBox.Show("Resmi Java " + reqJava + " indirilemedi. İnternet bağlantınızı kontrol edin.", "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                });
                return;
            }

            string verJson = File.ReadAllText(jsonPath, Encoding.UTF8);
            string assetsRoot = Path.Combine(mcRoot, "assets");
            string libRoot = Path.Combine(mcRoot, "libraries");
            string nativesDir = Path.Combine(verDir, "natives");
            Directory.CreateDirectory(nativesDir);

            Match mIdx = Regex.Match(verJson, "\"assetIndex\"\\s*:\\s*\\{[^\\}]*\"id\"\\s*:\\s*\"([^\"]+)\"");
            string assetIndex = mIdx.Success ? mIdx.Groups[1].Value : verId;

            // Auto-repair missing Windows natives (.dll) or missing asset objects (prevents missing textures/audio/crashes!)
            bool needsNatives = verJson.IndexOf("natives-windows", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                Directory.GetFiles(nativesDir, "*.dll").Length == 0;
            bool needsAssets = GetMissingAssetHashes(assetsRoot, assetIndex).Count > 0;
            if (needsNatives || needsAssets) {
                UpdateStatus(verId + " eksik doku/ses veya Windows natives dosyaları tamamlanıyor...");
                Task.Run(() => {
                    try {
                        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                        if (needsNatives) {
                            DownloadLibrariesAndNatives(verJson, libRoot, nativesDir, (m, p) => {
                                SetVerStatus(m, p);
                                Dispatcher.BeginInvoke((Action)(() => UpdateStatus(m)));
                            }, 5, 35);
                        }
                        if (needsAssets) {
                            DownloadAssetsFromIndex(assetsRoot, assetIndex, (m, p) => {
                                SetVerStatus(m, p);
                                Dispatcher.BeginInvoke((Action)(() => UpdateStatus(m)));
                            }, 35, 98);
                        }
                        Dispatcher.BeginInvoke((Action)(() => {
                            SetVerStatus(verId + " tüm varlıkları doğrulandı, oyun başlatılıyor...", 100);
                            LaunchJavaEditionDirect(verId, serverAddress, useNetBoost, javaExe, verJson, mcRoot, jarPath, nativesDir, assetIndex);
                        }));
                    } catch (Exception ex) {
                        Dispatcher.BeginInvoke((Action)(() => UpdateStatus("Varlık tamamlama hatası: " + ex.Message)));
                    }
                });
                return;
            }

            LaunchJavaEditionDirect(verId, serverAddress, useNetBoost, javaExe, verJson, mcRoot, jarPath, nativesDir, assetIndex);
        } catch (Exception ex) {
            MessageBox.Show("Java sürümü başlatılamadı: " + ex.Message, "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LaunchJavaEditionDirect(string verId, string serverAddress, bool useNetBoost, string javaExe, string verJson, string mcRoot, string jarPath, string nativesDir, string assetIndex) {
        try {
            string profileGameDir = GetProfileGameDir(verId);
            Match mMain = Regex.Match(verJson, "\"mainClass\"\\s*:\\s*\"([^\"]+)\"");
            string mainClass = mMain.Success ? mMain.Groups[1].Value : "net.minecraft.client.main.Main";

            // Build deduplicated Windows-x64-only classpath (preserving Fabric library order first)
            StringBuilder cp = new StringBuilder();
            string libRoot = Path.Combine(mcRoot, "libraries");
            var addedJars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match lm in Regex.Matches(verJson, "\"artifact\"\\s*:\\s*\\{[^\\}]*\"path\"\\s*:\\s*\"([^\"]+)\"")) {
                string rel = lm.Groups[1].Value;
                if (!IsWindowsX64LibraryAllowed(rel)) continue;
                string fp = Path.Combine(libRoot, rel.Replace('/', '\\'));
                if (File.Exists(fp) && addedJars.Add(fp)) {
                    cp.Append(fp).Append(';');
                    if (IsWindowsNativeJar(rel)) ExtractWindowsNatives(fp, nativesDir);
                }
            }
            cp.Append(jarPath);

            // Optional direct server join (with NetBoost support)
            string serverArgs = "";
            if (!string.IsNullOrWhiteSpace(serverAddress)) {
                string connectTarget = serverAddress.Trim();
                string host = connectTarget;
                int port = 25565;
                if (host.Contains(":")) {
                    string[] parts = host.Split(':');
                    host = parts[0];
                    int.TryParse(parts[1], out port);
                }
                if (useNetBoost) {
                    if (activeTunnel != null) { activeTunnel.Dispose(); activeTunnel = null; }
                    activeTunnel = new NetBoostTunnel(host, port);
                    host = "127.0.0.1";
                    port = activeTunnel.LocalPort;
                }
                string baseVer = verId.Replace("fabric-", "");
                if (baseVer.StartsWith("1.20") || baseVer.StartsWith("1.21")) {
                    serverArgs = string.Format(" --quickPlayMultiplayer \"{0}:{1}\"", host, port);
                } else {
                    serverArgs = string.Format(" --server \"{0}\" --port {1}", host, port);
                }
            }

            string uuid = Guid.NewGuid().ToString("N");
            string jvmArgs = string.Format(
                "-Xms1G -Xmx{9}G -XX:+UseG1GC -XX:+UnlockExperimentalVMOptions -XX:G1NewSizePercent=20 -XX:MaxGCPauseMillis=25 " +
                "-Djava.library.path=\"{0}\" -cp \"{1}\" {2} --username \"{3}\" --version \"{4}\" --gameDir \"{5}\" " +
                "--assetsDir \"{6}\" --assetIndex \"{7}\" --uuid {8} --accessToken 0 --userType legacy{10}",
                nativesDir, cp.ToString(), mainClass, selectedAccount, verId, profileGameDir,
                Path.Combine(mcRoot, "assets"), assetIndex, uuid, javaRamGb, serverArgs
            );

            Process p = Process.Start(new ProcessStartInfo {
                FileName = javaExe,
                Arguments = jvmArgs,
                WorkingDirectory = profileGameDir,
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (p != null) {
                TrackGameSession(p, "Java " + verId);
                TrySendDiscordRpcAsync("Minecraft Java " + verId);
                AttachJavaCrashHelper(p, verId, profileGameDir);
                UpdateStatus("Minecraft Java " + verId + " başlatıldı (RAM: " + javaRamGb + " GB, İzole Profil: " + verId + ").");
                WindowState = WindowState.Minimized;
            }
        } catch (Exception ex) {
            MessageBox.Show("Java sürümü başlatılamadı: " + ex.Message, "AAE Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void AttachJavaCrashHelper(Process proc, string verId, string profileDir) {
        Task.Run(() => {
            try {
                string stderr = "";
                try { stderr = proc.StandardError.ReadToEnd(); } catch { }
                proc.WaitForExit();
                int code = proc.ExitCode;
                if (code != 0) {
                    string logPath = Path.Combine(profileDir, @"logs\latest.log");
                    string tail = "";
                    if (File.Exists(logPath)) {
                        string[] lines = File.ReadAllLines(logPath);
                        int start = Math.Max(0, lines.Length - 22);
                        StringBuilder sb = new StringBuilder();
                        for (int i = start; i < lines.Length; i++) sb.AppendLine(lines[i]);
                        tail = sb.ToString().Trim();
                    }
                    if (string.IsNullOrEmpty(tail) && !string.IsNullOrEmpty(stderr)) {
                        tail = stderr.Length > 1200 ? stderr.Substring(stderr.Length - 1200) : stderr;
                    }
                    Dispatcher.Invoke(() => {
                        WindowState = WindowState.Normal;
                        Activate();
                        MessageBox.Show(
                            "Minecraft Java " + verId + " beklenmedik şekilde kapandı (Çıkış Kodu: " + code + ").\n\nSon Hata Özeti:\n" + tail,
                            "AAE Java Çökme Raporu", MessageBoxButton.OK, MessageBoxImage.Warning
                        );
                    });
                } else {
                    Dispatcher.Invoke(() => {
                        WindowState = WindowState.Normal;
                        UpdateStatus("Minecraft Java " + verId + " temiz kapatıldı.");
                    });
                }
            } catch { }
        });
    }

    // =========================================================================
    // HELPERS
    // =========================================================================
    private void SaveServersDat() {
        try {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms)) {
                bw.Write((byte)10); bw.Write((ushort)0);
                bw.Write((byte)9); WriteBE16(bw, 7); bw.Write(Encoding.UTF8.GetBytes("servers"));
                bw.Write((byte)10); WriteBE32(bw, serverEntries.Count);
                foreach (var s in serverEntries) {
                    WriteNbtString(bw, "name", s.Item1);
                    WriteNbtString(bw, "ip", s.Item2);
                    bw.Write((byte)0);
                }
                bw.Write((byte)0);
                File.WriteAllBytes(Path.Combine(gameDir, "servers.dat"), ms.ToArray());
            }
        } catch { }
    }

    private static void WriteBE16(BinaryWriter bw, int v) { bw.Write((byte)((v >> 8) & 0xFF)); bw.Write((byte)(v & 0xFF)); }
    private static void WriteBE32(BinaryWriter bw, int v) { bw.Write((byte)((v >> 24) & 0xFF)); bw.Write((byte)((v >> 16) & 0xFF)); bw.Write((byte)((v >> 8) & 0xFF)); bw.Write((byte)(v & 0xFF)); }
    private static void WriteNbtString(BinaryWriter bw, string k, string v) {
        byte[] kb = Encoding.UTF8.GetBytes(k), vb = Encoding.UTF8.GetBytes(v);
        bw.Write((byte)8); WriteBE16(bw, kb.Length); bw.Write(kb); WriteBE16(bw, vb.Length); bw.Write(vb);
    }

    private void UpdateStatus(string msg) {
        if (lblStatus != null) lblStatus.Text = msg;
    }

    private Button MakeIconActionButton(string text, Brush bg, Brush fg, double width, double height) {
        Button b = new Button {
            Content = text,
            Background = bg,
            Foreground = fg,
            BorderBrush = BrushFrom("#30FFFFFF"),
            BorderThickness = new Thickness(1),
            Height = height,
            Padding = new Thickness(12, 0, 12, 0),
            Style = (Style)themeDict["RoundedButton"]
        };
        if (!double.IsNaN(width)) b.Width = width;
        return b;
    }

    private static System.Windows.Shapes.Path MakeGlyph(string data, double w, double h, Brush stroke, double thickness) {
        return new System.Windows.Shapes.Path {
            Data = Geometry.Parse(data),
            Width = w, Height = h,
            Stretch = Stretch.Uniform,
            Stroke = stroke,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static System.Windows.Shapes.Path MakeFilledGlyph(string data, double w, double h, Brush fill) {
        return new System.Windows.Shapes.Path {
            Data = Geometry.Parse(data),
            Width = w, Height = h,
            Stretch = Stretch.Uniform,
            Fill = fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static SolidColorBrush BrushFrom(string hex) {
        SolidColorBrush b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        b.Freeze();
        return b;
    }
}
