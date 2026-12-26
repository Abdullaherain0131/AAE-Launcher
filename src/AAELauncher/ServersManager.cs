using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.IO.Path;

public partial class AAELauncherWindow : Window {
    private sealed class UserServerEntry {
        public string Name;
        public string Ip;
        public string IconBase64;
        public byte? AcceptTextures;
        public byte? Hidden;

        // Cached live ping state so reordering/removing preserves already-measured results
        public bool PingMeasured;
        public bool PingOnline;
        public long PingMs;
    }

    private sealed class UserServerRowView {
        public int Index;
        public UserServerEntry Entry;
        public Border RowBorder;
        public Border PingBadge;
        public Ellipse PingDot;
        public TextBlock PingLabel;
    }

    private readonly List<UserServerEntry> userServerEntries = new List<UserServerEntry>();
    private readonly List<UserServerRowView> userServerRowViews = new List<UserServerRowView>();
    private int selectedUserServerIndex = -1;
    private int serverPingGeneration = 0;
    private bool hasInitialServersPinged = false;

    private StackPanel pnlUserServersHost;
    private Grid grdUserServersColHead;
    private TextBlock lblUserServersCount;
    private TextBox txtUserInviteInput;
    private TextBlock lblUserInvitePlaceholder;

    // =========================================================================
    // CLEAN, AD-FREE USER-FIRST SERVERS VIEW (Contract for @app-polish)
    // =========================================================================
    private void BuildCleanServersView() {
        viewServers = new Grid { Visibility = Visibility.Collapsed };
        viewServers.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header + primary actions
        viewServers.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Slim Ping Boost + Legacy Compatibility strip
        viewServers.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // User server list / Empty state
        viewServers.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Clean aae:// Invite Code bar

        // --- ROW 0: CLEAN HEADER + ACTIONS ---
        Grid headerRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        StackPanel titleLine = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleLine.Children.Add(new TextBlock {
            Text = "SUNUCULARIM",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center
        });

        lblUserServersCount = new TextBlock {
            Text = "0 sunucu",
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = AccentCyan
        };
        Border countPill = new Border {
            Background = BrushFrom("#16203D"),
            BorderBrush = BrushFrom("#2C3E6E"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 2, 9, 2),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = lblUserServersCount
        };
        titleLine.Children.Add(countPill);
        titleStack.Children.Add(titleLine);

        titleStack.Children.Add(new TextBlock {
            Text = "Kendi sunucularını yönet, ping ölç ve tek tıkla bağlan.",
            FontSize = 12,
            Foreground = TextSecondary,
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(titleStack, 0);
        headerRow.Children.Add(titleStack);

        StackPanel headerActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        Button btnPingAll = MakeIconActionButton("Ping Ölç", BgCardAlt, AccentCyan, 108, 34);
        btnPingAll.BorderBrush = BrushFrom("#2B3C68");
        btnPingAll.ToolTip = "Listedeki tüm sunucuların gecikmesini ölç";
        btnPingAll.Click += (s, e) => MeasureAllUserServerPings();

        Button btnAddServer = MakeIconActionButton("+ Sunucu Ekle", BrushFrom("#7C3AED"), Brushes.White, 132, 34);
        btnAddServer.Margin = new Thickness(8, 0, 0, 0);
        btnAddServer.ToolTip = "Listene yeni bir sunucu ekle";
        btnAddServer.Click += (s, e) => PromptAddUserServer();

        headerActions.Children.Add(btnPingAll);
        headerActions.Children.Add(btnAddServer);
        Grid.SetColumn(headerActions, 1);
        headerRow.Children.Add(headerActions);

        Grid.SetRow(headerRow, 0);
        viewServers.Children.Add(headerRow);

        // --- ROW 1: SLIM TOP CONTROL STRIP (Ping Düşürücü + Eski Sunucu Uyumluluğu) ---
        Border controlStrip = new Border {
            Background = BgCard,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 9, 14, 9),
            Margin = new Thickness(0, 0, 0, 12)
        };
        Grid stripGrid = new Grid();
        stripGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        stripGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stripGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Left: Ping Düşürücü
        StackPanel boostPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Border boostIconBox = new Border {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(8),
            Background = BrushFrom("#1B233D"),
            Margin = new Thickness(0, 0, 10, 0),
            Child = MakeGlyph("M 9,1 L 3,9 H 8 L 7,15 L 13,7 H 8 Z", 13, 13, AccentGold, 1.6)
        };
        boostPanel.Children.Add(boostIconBox);

        StackPanel boostText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        boostText.Children.Add(new TextBlock {
            Text = "Ping Düşürücü",
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary
        });
        boostText.Children.Add(new TextBlock {
            Text = "Bağlantı gecikmesini azaltır",
            FontSize = 10.5,
            Foreground = TextMuted
        });
        boostPanel.Children.Add(boostText);

        tglNetBoost = new ToggleButton {
            IsChecked = true,
            Style = (Style)themeDict["ToggleSwitchStyle"],
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Sunucu bağlantılarında gecikmeyi azaltır"
        };
        tglNetBoost.Click += (s, e) => {
            UpdateStatus(tglNetBoost.IsChecked == true ? "Ping Düşürücü açık." : "Ping Düşürücü kapatıldı.");
        };
        boostPanel.Children.Add(tglNetBoost);
        Grid.SetColumn(boostPanel, 0);
        stripGrid.Children.Add(boostPanel);

        // Center subtle vertical separator
        Border stripDivider = new Border {
            Width = 1,
            Height = 26,
            Background = BrushFrom("#222E4F"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(stripDivider, 1);
        stripGrid.Children.Add(stripDivider);

        // Right: Eski Sunucu Uyumluluğu
        StackPanel compatPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Border compatIconBox = new Border {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(8),
            Background = BrushFrom("#162440"),
            Margin = new Thickness(0, 0, 10, 0),
            Child = MakeGlyph("M 8,2 L 14,5.5 L 8,9 L 2,5.5 Z M 2,9.5 L 8,13 L 14,9.5", 13, 13, AccentCyan, 1.55)
        };
        compatPanel.Children.Add(compatIconBox);

        compatPanel.Children.Add(new TextBlock {
            Text = "Eski Sunucu Uyumluluğu",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        });

        cmbViaProxyVer = new ComboBox {
            Width = 172,
            Height = 30,
            Style = (Style)themeDict["ModernComboBox"],
            ToolTip = "Eski sürüm bir sunucuya girerken hedef sürümü seç"
        };
        string[] compatVersions = new[] {
            "Doğrudan (Otomatik)",
            "1.21.4",
            "1.21.1",
            "1.20.4",
            "1.20.1",
            "1.19.4",
            "1.18.2",
            "1.16.5",
            "1.12.2",
            "1.8.9"
        };
        foreach (string v in compatVersions) {
            cmbViaProxyVer.Items.Add(v);
        }
        cmbViaProxyVer.SelectedIndex = 0;
        compatPanel.Children.Add(cmbViaProxyVer);
        Grid.SetColumn(compatPanel, 2);
        stripGrid.Children.Add(compatPanel);

        controlStrip.Child = stripGrid;
        Grid.SetRow(controlStrip, 1);
        viewServers.Children.Add(controlStrip);

        // --- ROW 2: USER SERVERS LIST CARD (or clean empty state) ---
        Border listCard = new Border {
            Background = BgCard,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 10, 12, 10)
        };
        DockPanel listDock = new DockPanel();

        grdUserServersColHead = new Grid { Margin = new Thickness(12, 2, 14, 8) };
        grdUserServersColHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grdUserServersColHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });
        grdUserServersColHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });

        TextBlock chServer = new TextBlock { Text = "SUNUCU", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted };
        TextBlock chPing = new TextBlock { Text = "PİNG", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Center };
        TextBlock chActions = new TextBlock { Text = "İŞLEMLER", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(chServer, 0);
        Grid.SetColumn(chPing, 1);
        Grid.SetColumn(chActions, 2);
        grdUserServersColHead.Children.Add(chServer);
        grdUserServersColHead.Children.Add(chPing);
        grdUserServersColHead.Children.Add(chActions);

        DockPanel.SetDock(grdUserServersColHead, Dock.Top);
        listDock.Children.Add(grdUserServersColHead);

        ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        pnlUserServersHost = new StackPanel();
        sv.Content = pnlUserServersHost;
        listDock.Children.Add(sv);

        listCard.Child = listDock;
        Grid.SetRow(listCard, 2);
        viewServers.Children.Add(listCard);

        // --- ROW 3: CLEAN DAVET KODU (aae://) BAR ---
        UIElement inviteBar = BuildCleanInviteBar();
        Grid.SetRow(inviteBar, 3);
        viewServers.Children.Add(inviteBar);

        // Load only the user's OWN saved servers from %APPDATA%\horizon\servers.dat
        LoadUserServersFromDat();
        RenderUserServersList();

        // Measure live pings gently the first time the Servers tab becomes visible
        viewServers.IsVisibleChanged += (s, e) => {
            if (viewServers.Visibility == Visibility.Visible && !hasInitialServersPinged && userServerEntries.Count > 0) {
                hasInitialServersPinged = true;
                MeasureAllUserServerPings();
            }
        };

        contentHost.Children.Add(viewServers);
    }

    private void RefreshCleanServersView() {
        LoadUserServersFromDat();
        RenderUserServersList();
        if (userServerEntries.Count > 0) {
            MeasureAllUserServerPings();
        }
    }

    // =========================================================================
    // CLEAN DAVET KODU (aae://) BAR
    // =========================================================================
    private UIElement BuildCleanInviteBar() {
        Border bar = new Border {
            Background = BgCard,
            BorderBrush = BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 9, 14, 9),
            Margin = new Thickness(0, 12, 0, 0)
        };
        Grid g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        StackPanel lblPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        lblPanel.Children.Add(MakeGlyph("M 6,10 L 10,6 M 4.5,7.5 L 2.5,9.5 C 1.2,10.8 1.2,12.8 2.5,14 C 3.8,15.2 5.8,15.2 7,14 L 9,12 M 7,4 L 9,2 C 10.2,0.8 12.2,0.8 13.5,2 C 14.8,3.2 14.8,5.2 13.5,6.5 L 11.5,8.5", 14, 14, AccentCyan, 1.55));
        lblPanel.Children.Add(new TextBlock {
            Text = "Davet Kodu",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = AccentCyan,
            Margin = new Thickness(7, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(lblPanel, 0);
        g.Children.Add(lblPanel);

        Grid inputWrap = new Grid { Margin = new Thickness(0, 0, 10, 0) };
        txtUserInviteInput = new TextBox {
            Height = 32,
            Text = "",
            Style = (Style)themeDict["ModernTextBox"],
            VerticalContentAlignment = VerticalAlignment.Center
        };
        lblUserInvitePlaceholder = new TextBlock {
            Text = "aae://sunucu.adresi veya IP gir...",
            FontSize = 12,
            Foreground = TextMuted,
            Margin = new Thickness(12, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        txtUserInviteInput.TextChanged += (s, e) => {
            lblUserInvitePlaceholder.Visibility = string.IsNullOrEmpty(txtUserInviteInput.Text) ? Visibility.Visible : Visibility.Collapsed;
        };
        txtUserInviteInput.KeyDown += (s, e) => {
            if (e.Key == Key.Enter) {
                ConnectToUserServer(txtUserInviteInput.Text);
                e.Handled = true;
            }
        };
        inputWrap.Children.Add(txtUserInviteInput);
        inputWrap.Children.Add(lblUserInvitePlaceholder);
        Grid.SetColumn(inputWrap, 1);
        g.Children.Add(inputWrap);

        Button btnJoinInvite = MakeIconActionButton("Katıl", AccentGreen, Brushes.White, 92, 32);
        btnJoinInvite.Margin = new Thickness(0, 0, 8, 0);
        btnJoinInvite.Click += (s, e) => ConnectToUserServer(txtUserInviteInput.Text);
        Grid.SetColumn(btnJoinInvite, 2);
        g.Children.Add(btnJoinInvite);

        Button btnCopyInvite = MakeIconActionButton("Kopyala", BgCardAlt, TextPrimary, 98, 32);
        btnCopyInvite.BorderBrush = BrushFrom("#2B3C68");
        btnCopyInvite.ToolTip = "Seçili sunucunun aae:// davet kodunu panoya kopyala";
        btnCopyInvite.Click += (s, e) => {
            if (selectedUserServerIndex >= 0 && selectedUserServerIndex < userServerEntries.Count) {
                CopyServerInviteCode(userServerEntries[selectedUserServerIndex].Ip);
            } else if (!string.IsNullOrWhiteSpace(txtUserInviteInput.Text)) {
                string cleanAddr = NormalizeServerAddress(txtUserInviteInput.Text);
                if (!string.IsNullOrEmpty(cleanAddr)) CopyServerInviteCode(cleanAddr);
            } else {
                UpdateStatus("Davet kodu kopyalamak için önce bir sunucu seç veya ekle.");
            }
        };
        Grid.SetColumn(btnCopyInvite, 3);
        g.Children.Add(btnCopyInvite);

        bar.Child = g;
        return bar;
    }

    // =========================================================================
    // RENDERING USER SERVER LIST & EMPTY STATE
    // =========================================================================
    private void RenderUserServersList() {
        if (pnlUserServersHost == null) return;
        pnlUserServersHost.Children.Clear();
        userServerRowViews.Clear();

        if (lblUserServersCount != null) {
            lblUserServersCount.Text = userServerEntries.Count + " sunucu";
        }

        if (userServerEntries.Count == 0) {
            selectedUserServerIndex = -1;
            if (grdUserServersColHead != null) grdUserServersColHead.Visibility = Visibility.Collapsed;
            pnlUserServersHost.Children.Add(BuildEmptyServersState());
            return;
        }

        if (grdUserServersColHead != null) grdUserServersColHead.Visibility = Visibility.Visible;

        if (selectedUserServerIndex < 0 || selectedUserServerIndex >= userServerEntries.Count) {
            selectedUserServerIndex = 0;
        }

        for (int i = 0; i < userServerEntries.Count; i++) {
            UserServerRowView rowView = CreateUserServerRow(userServerEntries[i], i);
            userServerRowViews.Add(rowView);
            pnlUserServersHost.Children.Add(rowView.RowBorder);
        }

        SelectUserServerByIndex(selectedUserServerIndex);
    }

    private UIElement BuildEmptyServersState() {
        Border emptyWrap = new Border {
            Padding = new Thickness(24, 54, 24, 54),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        StackPanel sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        Border iconBadge = new Border {
            Width = 58,
            Height = 58,
            CornerRadius = new CornerRadius(16),
            Background = BrushFrom("#16203E"),
            BorderBrush = BrushFrom("#2F4173"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14),
            Child = MakeGlyph("M 2,3.5 H 14 V 7 H 2 Z M 2,9.5 H 14 V 13 H 2 Z M 4.5,5.25 H 5.5 M 4.5,11.25 H 5.5", 24, 24, AccentCyan, 1.55)
        };
        sp.Children.Add(iconBadge);

        sp.Children.Add(new TextBlock {
            Text = "Henüz kayıtlı sunucun yok",
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Foreground = TextPrimary,
            HorizontalAlignment = HorizontalAlignment.Center
        });

        sp.Children.Add(new TextBlock {
            Text = "Kendi sunucunu ekle veya arkadaş davet koduyla katıl.",
            FontSize = 12.5,
            Foreground = TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 6, 0, 18)
        });

        Button btnFirstAdd = MakeIconActionButton("+ Sunucu Ekle", BrushFrom("#7C3AED"), Brushes.White, 152, 36);
        btnFirstAdd.HorizontalAlignment = HorizontalAlignment.Center;
        btnFirstAdd.Click += (s, e) => PromptAddUserServer();
        sp.Children.Add(btnFirstAdd);

        emptyWrap.Child = sp;
        return emptyWrap;
    }

    private UserServerRowView CreateUserServerRow(UserServerEntry entry, int index) {
        UserServerRowView rowView = new UserServerRowView {
            Index = index,
            Entry = entry
        };

        Border row = new Border {
            Background = BrushFrom("#0F1526"),
            BorderBrush = BrushFrom("#1F2A46"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 3, 0, 3),
            Cursor = Cursors.Hand
        };

        Grid g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Avatar/icon
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Name & IP
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) }); // Ping badge
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Action buttons

        // Col 0: Server icon (from NBT base64 icon or clean monogram)
        UIElement avatar = CreateServerAvatarVisual(entry);
        Grid.SetColumn(avatar, 0);
        g.Children.Add(avatar);

        // Col 1: Clean server name + IP
        string displayName = StripMinecraftFormatting(entry.Name);
        if (string.IsNullOrWhiteSpace(displayName)) displayName = entry.Ip;

        StackPanel infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 12, 0) };
        infoStack.Children.Add(new TextBlock {
            Text = displayName,
            FontSize = 13.2,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        infoStack.Children.Add(new TextBlock {
            Text = entry.Ip,
            FontSize = 11.4,
            Foreground = TextMuted,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        });
        Grid.SetColumn(infoStack, 1);
        g.Children.Add(infoStack);

        // Col 2: Color-coded Ping Pill Badge
        Ellipse pingDot = new Ellipse {
            Width = 6,
            Height = 6,
            Fill = TextMuted,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        TextBlock pingText = new TextBlock {
            Text = "—",
            FontSize = 11.2,
            FontWeight = FontWeights.Bold,
            Foreground = TextMuted,
            VerticalAlignment = VerticalAlignment.Center
        };
        StackPanel pingInner = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        pingInner.Children.Add(pingDot);
        pingInner.Children.Add(pingText);

        Border pingBadge = new Border {
            MinWidth = 76,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 4, 9, 4),
            Background = BrushFrom("#161E36"),
            BorderBrush = BrushFrom("#283559"),
            BorderThickness = new Thickness(1),
            Child = pingInner
        };
        Grid.SetColumn(pingBadge, 2);
        g.Children.Add(pingBadge);

        // Col 3: Reorder + Invite Copy + Remove + 1-click Bağlan
        StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        int capturedIdx = index;

        Button btnUp = MakeCompactServerIconButton("M 2,7 L 6,3 L 10,7", 10, TextSecondary, "Yukarı Taşı", false);
        if (index == 0) {
            btnUp.IsEnabled = false;
            btnUp.Opacity = 0.32;
        } else {
            btnUp.Click += (s, e) => MoveUserServer(capturedIdx, -1);
        }

        Button btnDown = MakeCompactServerIconButton("M 2,3 L 6,7 L 10,3", 10, TextSecondary, "Aşağı Taşı", false);
        btnDown.Margin = new Thickness(4, 0, 0, 0);
        if (index >= userServerEntries.Count - 1) {
            btnDown.IsEnabled = false;
            btnDown.Opacity = 0.32;
        } else {
            btnDown.Click += (s, e) => MoveUserServer(capturedIdx, 1);
        }

        Button btnCopy = MakeCompactServerIconButton("M 5,5 H 12 V 12 H 5 Z M 2,8.5 V 2 H 8.5", 11, AccentCyan, "Davet Kodu Kopyala (aae://)", false);
        btnCopy.Margin = new Thickness(4, 0, 0, 0);
        btnCopy.Click += (s, e) => {
            SelectUserServerByIndex(capturedIdx);
            CopyServerInviteCode(entry.Ip);
        };

        Button btnDel = MakeCompactServerIconButton("M 2,2 L 10,10 M 10,2 L 2,10", 9, AccentRose, "Sunucuyu Kaldır", true);
        btnDel.Margin = new Thickness(4, 0, 0, 0);
        btnDel.Click += (s, e) => RemoveUserServer(capturedIdx);

        Button btnConnect = MakeIconActionButton("Bağlan", AccentGreen, Brushes.White, 82, 30);
        btnConnect.Margin = new Thickness(8, 0, 0, 0);
        btnConnect.FontSize = 12;
        btnConnect.Click += (s, e) => {
            SelectUserServerByIndex(capturedIdx);
            ConnectToUserServer(entry.Ip);
        };

        actions.Children.Add(btnUp);
        actions.Children.Add(btnDown);
        actions.Children.Add(btnCopy);
        actions.Children.Add(btnDel);
        actions.Children.Add(btnConnect);
        Grid.SetColumn(actions, 3);
        g.Children.Add(actions);

        row.Child = g;
        rowView.RowBorder = row;
        rowView.PingBadge = pingBadge;
        rowView.PingDot = pingDot;
        rowView.PingLabel = pingText;

        // Restore cached ping visual if already measured
        if (entry.PingMeasured) {
            ApplyCachedPingVisual(rowView, entry);
        }

        row.MouseLeftButtonDown += (s, e) => {
            SelectUserServerByIndex(capturedIdx);
            if (e.ClickCount == 2) {
                ConnectToUserServer(entry.Ip);
            }
        };
        row.MouseEnter += (s, e) => {
            if (selectedUserServerIndex != capturedIdx) {
                row.Background = BrushFrom("#141D35");
                row.BorderBrush = BrushFrom("#2F3F6B");
            }
        };
        row.MouseLeave += (s, e) => {
            if (selectedUserServerIndex != capturedIdx) {
                row.Background = BrushFrom("#0F1526");
                row.BorderBrush = BrushFrom("#1F2A46");
            }
        };

        return rowView;
    }

    private UIElement CreateServerAvatarVisual(UserServerEntry entry) {
        Border box = new Border {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(9),
            Background = BrushFrom("#182240"),
            BorderBrush = BrushFrom("#2B3B66"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (!string.IsNullOrEmpty(entry.IconBase64)) {
            try {
                byte[] imgBytes = Convert.FromBase64String(entry.IconBase64.Trim());
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = new MemoryStream(imgBytes);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                Image img = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
                box.Child = img;
                return box;
            } catch { }
        }

        string label = StripMinecraftFormatting(entry.Name);
        if (string.IsNullOrWhiteSpace(label)) label = entry.Ip ?? "S";
        string initial = label.Trim().Substring(0, 1).ToUpperInvariant();
        box.Child = new TextBlock {
            Text = initial,
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = AccentCyan,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return box;
    }

    private Button MakeCompactServerIconButton(string glyphData, double glyphSize, Brush stroke, string tooltip, bool isDanger) {
        Button btn = new Button {
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            Background = isDanger ? BrushFrom("#271626") : BrushFrom("#161F38"),
            BorderBrush = isDanger ? BrushFrom("#5B2338") : BrushFrom("#28365C"),
            BorderThickness = new Thickness(1),
            ToolTip = tooltip,
            Style = (Style)themeDict["RoundedButton"],
            Content = MakeGlyph(glyphData, glyphSize, glyphSize, stroke, 1.55)
        };
        return btn;
    }

    private void SelectUserServerByIndex(int index) {
        if (index < 0 || index >= userServerEntries.Count) {
            selectedUserServerIndex = -1;
            return;
        }
        selectedUserServerIndex = index;

        for (int i = 0; i < userServerRowViews.Count; i++) {
            bool sel = (i == index);
            userServerRowViews[i].RowBorder.Background = sel ? BrushFrom("#182242") : BrushFrom("#0F1526");
            userServerRowViews[i].RowBorder.BorderBrush = sel ? AccentCyan : BrushFrom("#1F2A46");
        }
    }

    // =========================================================================
    // USER SERVER ACTIONS (ADD / REMOVE / REORDER / CONNECT / INVITE / PING)
    // =========================================================================
    private void PromptAddUserServer() {
        ShowModal("Sunucu Ekle", "Sunucu Adı (isteğe bağlı)", "", "Sunucu Adresi (IP veya aae://)", "", (nameRaw, ipRaw) => {
            string cleanIp = NormalizeServerAddress(ipRaw);
            if (string.IsNullOrWhiteSpace(cleanIp)) {
                UpdateStatus("Geçerli bir sunucu adresi girin.");
                return;
            }
            string cleanName = string.IsNullOrWhiteSpace(nameRaw) ? cleanIp : nameRaw.Trim();

            UserServerEntry entry = new UserServerEntry {
                Name = cleanName,
                Ip = cleanIp
            };
            userServerEntries.Add(entry);
            selectedUserServerIndex = userServerEntries.Count - 1;
            SaveUserServersToDat();
            RenderUserServersList();

            if (selectedUserServerIndex >= 0 && selectedUserServerIndex < userServerRowViews.Count) {
                int gen = serverPingGeneration;
                MeasureSingleUserServerPing(userServerRowViews[selectedUserServerIndex], gen);
            }
            UpdateStatus("Sunucu eklendi: " + cleanName);
        });
    }

    private void MoveUserServer(int index, int delta) {
        int target = index + delta;
        if (index < 0 || index >= userServerEntries.Count || target < 0 || target >= userServerEntries.Count) return;

        UserServerEntry tmp = userServerEntries[index];
        userServerEntries[index] = userServerEntries[target];
        userServerEntries[target] = tmp;

        if (selectedUserServerIndex == index) selectedUserServerIndex = target;
        else if (selectedUserServerIndex == target) selectedUserServerIndex = index;

        SaveUserServersToDat();
        RenderUserServersList();
    }

    private void RemoveUserServer(int index) {
        if (index < 0 || index >= userServerEntries.Count) return;
        string removedName = StripMinecraftFormatting(userServerEntries[index].Name);
        if (string.IsNullOrWhiteSpace(removedName)) removedName = userServerEntries[index].Ip;

        userServerEntries.RemoveAt(index);
        Interlocked.Increment(ref serverPingGeneration);

        if (userServerEntries.Count == 0) {
            selectedUserServerIndex = -1;
        } else if (selectedUserServerIndex >= userServerEntries.Count) {
            selectedUserServerIndex = userServerEntries.Count - 1;
        }

        SaveUserServersToDat();
        RenderUserServersList();
        UpdateStatus("Sunucu kaldırıldı: " + removedName);
    }

    private void CopyServerInviteCode(string ip) {
        string clean = NormalizeServerAddress(ip);
        if (string.IsNullOrWhiteSpace(clean)) return;
        string code = "aae://" + clean;
        try { Clipboard.SetText(code); } catch { }
        if (txtUserInviteInput != null) txtUserInviteInput.Text = code;
        UpdateStatus("Davet kodu kopyalandı: " + code);
    }

    private void ConnectToUserServer(string rawAddress) {
        string addr = NormalizeServerAddress(rawAddress);
        if (string.IsNullOrWhiteSpace(addr)) {
            UpdateStatus("Lütfen geçerli bir sunucu adresi veya davet kodu girin.");
            return;
        }
        bool useBoost = (tglNetBoost != null && tglNetBoost.IsChecked == true);
        LaunchSelectedVersion(addr, useBoost);
    }

    private void MeasureAllUserServerPings() {
        if (userServerRowViews.Count == 0) {
            UpdateStatus("Ping ölçmek için önce bir sunucu ekle.");
            return;
        }
        int gen = Interlocked.Increment(ref serverPingGeneration);
        UpdateStatus("Sunucu pingleri ölçülüyor...");

        for (int i = 0; i < userServerRowViews.Count; i++) {
            MeasureSingleUserServerPing(userServerRowViews[i], gen);
        }
    }

    private void MeasureSingleUserServerPing(UserServerRowView row, int generation) {
        if (row == null || row.Entry == null) return;
        ApplyPingBadgeVisual(row, "Ölçülüyor...", AccentCyan, BrushFrom("#11263B"));

        string host;
        int port;
        if (!ParseHostAndPort(row.Entry.Ip, out host, out port)) {
            row.Entry.PingMeasured = true;
            row.Entry.PingOnline = false;
            ApplyCachedPingVisual(row, row.Entry);
            return;
        }

        Task.Run(() => {
            bool online = false;
            long ms = -1;
            TcpClient client = null;
            try {
                client = new TcpClient();
                client.NoDelay = true;
                Stopwatch sw = Stopwatch.StartNew();
                IAsyncResult ar = client.BeginConnect(host, port, null, null);
                if (ar.AsyncWaitHandle.WaitOne(2500)) {
                    client.EndConnect(ar);
                    sw.Stop();
                    online = true;
                    ms = Math.Max(1, sw.ElapsedMilliseconds);
                }
            } catch {
                online = false;
            } finally {
                if (client != null) {
                    try { client.Close(); } catch { }
                }
            }

            row.Entry.PingMeasured = true;
            row.Entry.PingOnline = online;
            row.Entry.PingMs = ms;

            Dispatcher.BeginInvoke((Action)(() => {
                if (generation != serverPingGeneration) return;
                ApplyCachedPingVisual(row, row.Entry);
            }));
        });
    }

    private void ApplyCachedPingVisual(UserServerRowView row, UserServerEntry entry) {
        if (!entry.PingOnline) {
            ApplyPingBadgeVisual(row, "Kapalı", AccentRose, BrushFrom("#2A1522"));
            return;
        }
        string label = entry.PingMs + " ms";
        if (entry.PingMs < 90) {
            ApplyPingBadgeVisual(row, label, AccentGreen, BrushFrom("#102B24"));
        } else if (entry.PingMs < 180) {
            ApplyPingBadgeVisual(row, label, AccentGold, BrushFrom("#2B2413"));
        } else {
            ApplyPingBadgeVisual(row, label, AccentRose, BrushFrom("#2A1522"));
        }
    }

    private static void ApplyPingBadgeVisual(UserServerRowView row, string text, Brush accent, Brush bg) {
        if (row == null || row.PingLabel == null || row.PingBadge == null || row.PingDot == null) return;
        row.PingLabel.Text = text;
        row.PingLabel.Foreground = accent;
        row.PingDot.Fill = accent;
        row.PingBadge.BorderBrush = accent;
        row.PingBadge.Background = bg;
    }

    // =========================================================================
    // MINIMAL NBT READER & WRITER FOR %APPDATA%\horizon\servers.dat
    // =========================================================================
    private void LoadUserServersFromDat() {
        userServerEntries.Clear();
        string datPath = Path.Combine(gameDir, "servers.dat");
        List<UserServerEntry> loaded = ReadServersDatNbtFile(datPath);
        if (loaded != null && loaded.Count > 0) {
            userServerEntries.AddRange(loaded);
        }
    }

    private void SaveUserServersToDat() {
        try {
            Directory.CreateDirectory(gameDir);
            string datPath = Path.Combine(gameDir, "servers.dat");
            WriteServersDatNbtFile(datPath, userServerEntries);
        } catch { }
    }

    private static List<UserServerEntry> ReadServersDatNbtFile(string path) {
        var result = new List<UserServerEntry>();
        if (!File.Exists(path)) return result;

        try {
            byte[] raw = File.ReadAllBytes(path);
            if (raw == null || raw.Length < 4) return result;

            Stream nbtStream = new MemoryStream(raw);
            if (raw[0] == 0x1F && raw[1] == 0x8B) {
                // Support GZip-compressed NBT transparently
                nbtStream = new GZipStream(nbtStream, CompressionMode.Decompress);
            }

            using (nbtStream)
            using (BinaryReader br = new BinaryReader(nbtStream, Encoding.UTF8)) {
                byte rootType = br.ReadByte();
                if (rootType != 10) return result; // Root must be TAG_Compound
                ReadNbtStringPayload(br); // Root compound name (typically empty)

                while (true) {
                    byte tagType = br.ReadByte();
                    if (tagType == 0) break; // TAG_End
                    string tagName = ReadNbtStringPayload(br);

                    if (tagName == "servers" && tagType == 9) { // TAG_List
                        byte elemType = br.ReadByte();
                        int count = ReadNbtBeInt32(br);
                        if (count < 0 || count > 2000) break;

                        for (int i = 0; i < count; i++) {
                            if (elemType == 10) {
                                UserServerEntry entry = ReadServerCompoundNbt(br);
                                if (entry != null && !string.IsNullOrWhiteSpace(entry.Ip)) {
                                    result.Add(entry);
                                }
                            } else {
                                SkipNbtTagPayload(br, elemType, 1);
                            }
                        }
                    } else {
                        SkipNbtTagPayload(br, tagType, 1);
                    }
                }
            }
        } catch {
            // Gracefully fall back to whatever valid entries were parsed (or empty clean state)
        }
        return result;
    }

    private static UserServerEntry ReadServerCompoundNbt(BinaryReader br) {
        UserServerEntry entry = new UserServerEntry();
        while (true) {
            byte t = br.ReadByte();
            if (t == 0) break; // TAG_End
            string fieldName = ReadNbtStringPayload(br);

            if (fieldName == "name" && t == 8) {
                entry.Name = ReadNbtStringPayload(br);
            } else if (fieldName == "ip" && t == 8) {
                entry.Ip = ReadNbtStringPayload(br).Trim();
            } else if (fieldName == "icon" && t == 8) {
                entry.IconBase64 = ReadNbtStringPayload(br);
            } else if (fieldName == "acceptTextures" && t == 1) {
                entry.AcceptTextures = br.ReadByte();
            } else if (fieldName == "hidden" && t == 1) {
                entry.Hidden = br.ReadByte();
            } else {
                SkipNbtTagPayload(br, t, 2);
            }
        }
        if (string.IsNullOrWhiteSpace(entry.Name) && !string.IsNullOrWhiteSpace(entry.Ip)) {
            entry.Name = entry.Ip;
        }
        return entry;
    }

    private static void WriteServersDatNbtFile(string path, List<UserServerEntry> entries) {
        using (MemoryStream ms = new MemoryStream())
        using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8)) {
            // Root TAG_Compound ("")
            bw.Write((byte)10);
            WriteNbtBeUInt16(bw, 0);

            // TAG_List "servers" of TAG_Compound (10)
            bw.Write((byte)9);
            byte[] listNameBytes = Encoding.UTF8.GetBytes("servers");
            WriteNbtBeUInt16(bw, listNameBytes.Length);
            bw.Write(listNameBytes);
            bw.Write((byte)10);
            WriteNbtBeInt32(bw, entries.Count);

            for (int i = 0; i < entries.Count; i++) {
                UserServerEntry item = entries[i];
                if (!string.IsNullOrEmpty(item.IconBase64)) {
                    byte[] iconBytes = Encoding.UTF8.GetBytes(item.IconBase64);
                    if (iconBytes.Length <= 65535) {
                        WriteNbtNamedString(bw, "icon", item.IconBase64);
                    }
                }
                WriteNbtNamedString(bw, "ip", item.Ip ?? "");
                WriteNbtNamedString(bw, "name", string.IsNullOrEmpty(item.Name) ? (item.Ip ?? "") : item.Name);
                if (item.AcceptTextures.HasValue) {
                    WriteNbtNamedByte(bw, "acceptTextures", item.AcceptTextures.Value);
                }
                if (item.Hidden.HasValue) {
                    WriteNbtNamedByte(bw, "hidden", item.Hidden.Value);
                }
                bw.Write((byte)0); // End of server compound
            }

            bw.Write((byte)0); // End of root compound
            File.WriteAllBytes(path, ms.ToArray());
        }
    }

    private static ushort ReadNbtBeUInt16(BinaryReader br) {
        byte[] b = br.ReadBytes(2);
        if (b.Length < 2) throw new EndOfStreamException();
        return (ushort)((b[0] << 8) | b[1]);
    }

    private static int ReadNbtBeInt32(BinaryReader br) {
        byte[] b = br.ReadBytes(4);
        if (b.Length < 4) throw new EndOfStreamException();
        return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
    }

    private static string ReadNbtStringPayload(BinaryReader br) {
        int len = ReadNbtBeUInt16(br);
        if (len == 0) return "";
        byte[] bytes = br.ReadBytes(len);
        if (bytes.Length < len) throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes);
    }

    private static void SkipNbtBytes(BinaryReader br, int count) {
        if (count <= 0) return;
        byte[] skipped = br.ReadBytes(count);
        if (skipped.Length < count) throw new EndOfStreamException();
    }

    private static void SkipNbtTagPayload(BinaryReader br, byte tagType, int depth) {
        if (depth > 32) throw new InvalidDataException("NBT nesting too deep.");
        switch (tagType) {
            case 0: return;
            case 1: SkipNbtBytes(br, 1); return;
            case 2: SkipNbtBytes(br, 2); return;
            case 3: SkipNbtBytes(br, 4); return;
            case 4: SkipNbtBytes(br, 8); return;
            case 5: SkipNbtBytes(br, 4); return;
            case 6: SkipNbtBytes(br, 8); return;
            case 7: {
                int len = ReadNbtBeInt32(br);
                if (len < 0 || len > 16 * 1024 * 1024) throw new InvalidDataException();
                SkipNbtBytes(br, len);
                return;
            }
            case 8: {
                int len = ReadNbtBeUInt16(br);
                SkipNbtBytes(br, len);
                return;
            }
            case 9: {
                byte childType = br.ReadByte();
                int count = ReadNbtBeInt32(br);
                if (count < 0 || count > 100000) throw new InvalidDataException();
                for (int i = 0; i < count; i++) {
                    SkipNbtTagPayload(br, childType, depth + 1);
                }
                return;
            }
            case 10: {
                while (true) {
                    byte childType = br.ReadByte();
                    if (childType == 0) break;
                    ReadNbtStringPayload(br);
                    SkipNbtTagPayload(br, childType, depth + 1);
                }
                return;
            }
            case 11: {
                int len = ReadNbtBeInt32(br);
                if (len < 0 || len > 4 * 1024 * 1024) throw new InvalidDataException();
                SkipNbtBytes(br, len * 4);
                return;
            }
            case 12: {
                int len = ReadNbtBeInt32(br);
                if (len < 0 || len > 2 * 1024 * 1024) throw new InvalidDataException();
                SkipNbtBytes(br, len * 8);
                return;
            }
            default:
                throw new InvalidDataException("Unknown NBT tag type: " + tagType);
        }
    }

    private static void WriteNbtBeUInt16(BinaryWriter bw, int value) {
        bw.Write((byte)((value >> 8) & 0xFF));
        bw.Write((byte)(value & 0xFF));
    }

    private static void WriteNbtBeInt32(BinaryWriter bw, int value) {
        bw.Write((byte)((value >> 24) & 0xFF));
        bw.Write((byte)((value >> 16) & 0xFF));
        bw.Write((byte)((value >> 8) & 0xFF));
        bw.Write((byte)(value & 0xFF));
    }

    private static void WriteNbtNamedString(BinaryWriter bw, string name, string value) {
        byte[] nb = Encoding.UTF8.GetBytes(name);
        byte[] vb = Encoding.UTF8.GetBytes(value ?? "");
        if (vb.Length > 65535) {
            vb = Encoding.UTF8.GetBytes((value ?? "").Substring(0, Math.Min(16000, (value ?? "").Length)));
        }
        bw.Write((byte)8);
        WriteNbtBeUInt16(bw, nb.Length);
        bw.Write(nb);
        WriteNbtBeUInt16(bw, vb.Length);
        bw.Write(vb);
    }

    private static void WriteNbtNamedByte(BinaryWriter bw, string name, byte value) {
        byte[] nb = Encoding.UTF8.GetBytes(name);
        bw.Write((byte)1);
        WriteNbtBeUInt16(bw, nb.Length);
        bw.Write(nb);
        bw.Write(value);
    }

    // =========================================================================
    // ADDRESS & FORMATTING HELPERS
    // =========================================================================
    private static string NormalizeServerAddress(string raw) {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = raw.Trim();
        if (s.StartsWith("aae://", StringComparison.OrdinalIgnoreCase)) {
            s = s.Substring(6).Trim();
        }
        s = s.TrimEnd('/');
        return s;
    }

    private static bool ParseHostAndPort(string raw, out string host, out int port) {
        host = "";
        port = 25565;
        string clean = NormalizeServerAddress(raw);
        if (string.IsNullOrWhiteSpace(clean)) return false;

        if (clean.StartsWith("[")) {
            int close = clean.IndexOf(']');
            if (close <= 1) return false;
            host = clean.Substring(1, close - 1).Trim();
            if (close + 1 < clean.Length && clean[close + 1] == ':') {
                int parsedPort;
                if (int.TryParse(clean.Substring(close + 2), out parsedPort) && parsedPort > 0 && parsedPort <= 65535) {
                    port = parsedPort;
                }
            }
            return !string.IsNullOrWhiteSpace(host);
        }

        int lastColon = clean.LastIndexOf(':');
        if (lastColon > 0 && clean.IndexOf(':') == lastColon) {
            host = clean.Substring(0, lastColon).Trim();
            int parsedPort;
            if (int.TryParse(clean.Substring(lastColon + 1).Trim(), out parsedPort) && parsedPort > 0 && parsedPort <= 65535) {
                port = parsedPort;
            }
        } else {
            host = clean;
        }
        return !string.IsNullOrWhiteSpace(host);
    }

    private static string StripMinecraftFormatting(string text) {
        if (string.IsNullOrEmpty(text)) return "";
        return Regex.Replace(text, "\u00A7.", "").Trim();
    }
}
