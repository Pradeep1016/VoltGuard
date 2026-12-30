using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace VoltGuard
{
    public class MainForm : Form
    {
        private readonly PowerEngine _powerEngine;
        private readonly ProcessGuard _processGuard;
        private readonly BatteryMonitor _batteryMonitor;
        private readonly AppSettings _settings;

        private readonly bool _startMinimized;
        private bool _isExiting = false;
        private bool _loadingUi = true;
        private bool _hasShownTrayHint = false;
        private bool _alertedHigh80 = false;
        private bool _alertedLow20 = false;
        private bool? _lastOnAcPower = null;
        private int _tickCount = 0;

        private PowerProfile _activeProfile = PowerProfile.Normal;
        private BatteryReading _lastReading = new BatteryReading();
        private List<AppGuardItem> _lastApps = new List<AppGuardItem>();
        private IntPtr _currentTrayHIcon = IntPtr.Zero;
        private Icon _currentTrayIcon = null;
        private int _lastTrayPct = -999;
        private PowerProfile _lastTrayProfile = (PowerProfile)(-1);
        private bool _lastTrayAc = false;

        private Timer _pollTimer;
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _miNormal, _miEco, _miDeep, _miUltra;
        private Icon _appIcon;

        // Navigation
        private Panel _sidebar;
        private NavTabButton _navDash, _navApps, _navHealth, _navSettings;
        private Panel _pageDash, _pageApps, _pageHealth, _pageSettings;
        private RoundedCard _sideStatusCard;
        private Label _lblSideMode, _lblSideMeta, _lblSideFocus;

        // Dashboard Controls
        private Label _lblDashBadge;
        private BatteryGauge _gauge;
        private Label _lblEtaVal, _lblHealthMiniVal;
        private ProfileCard _cardNormal, _cardEco, _cardDeep, _cardUltra;
        private SparklineChart _dashSpark;
        private Label _lblStatHz, _lblStatEcoApps, _lblStatProtApps;
        private ModernToggle _togAutoSwitch, _togEcoQos, _togRefresh60, _togIdleDim, _togFocusPause;

        // Apps Guard Controls
        private TextBox _txtAppSearch;
        private ListView _lvApps;
        private Label _lblAppsSummary;
        private ModernButton _btnToggleWhitelist;

        // Health Controls
        private Label _lblHHealth, _lblHHealthSub, _lblHCap, _lblHCapSub, _lblHCycles, _lblHCyclesSub, _lblHSaved, _lblHSavedSub;
        private SparklineChart _healthSpark;
        private Label _lblBaselineNote;

        // Settings Controls
        private ModernToggle _sTogStartup, _sTogStartMin, _sTogAutoSwitch, _sTogAutoUltra;
        private ModernToggle _sTogAlerts, _sTogFocusPause, _sTogVisualCut;
        private ComboBox _sCmbDefaultBat;
        private NumericUpDown _sNumUltraPct, _sNumIdleSec, _sNumBrightEco, _sNumBrightDeep, _sNumBrightUltra;
        private NumericUpDown _sNumAlertLow, _sNumAlertHigh;
        private Label _lblRestoreNotice;

        public MainForm(PowerEngine engine, ProcessGuard guard, bool startMinimized)
        {
            _powerEngine = engine;
            _processGuard = guard;
            _batteryMonitor = new BatteryMonitor();
            _settings = SettingsStore.LoadSettings();
            _startMinimized = startMinimized || _settings.StartMinimized;

            // Sync startup toggle with actual registry state
            _settings.StartWithWindows = SettingsStore.IsStartWithWindowsEnabled();

            // Load embedded icon safely
            try
            {
                _appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                _appIcon = SystemIcons.Shield;
            }

            // If previous run crashed before restoring, restore cleanly on start!
            if (_powerEngine.HasPendingRestore())
            {
                _powerEngine.RestoreOriginalSettings();
            }

            InitializeWindow();
            BuildSidebar();
            BuildDashboardPage();
            BuildAppsGuardPage();
            BuildHealthPage();
            BuildSettingsPage();
            BuildTray();

            _loadingUi = false;
            SelectTab(0);

            // Initial reading & smart profile selection
            _lastReading = _batteryMonitor.Read(_activeProfile);
            _lastOnAcPower = _lastReading.OnAcPower;
            ApplyInitialProfile();
            RefreshAllUi();

            // Start adaptive timer (5s when visible, 15s when minimized — near-zero CPU overhead)
            _pollTimer = new Timer();
            _pollTimer.Interval = _startMinimized ? 15000 : 5000;
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();

            if (_startMinimized)
            {
                WindowState = FormWindowState.Minimized;
                ShowInTaskbar = false;
                Opacity = 0;
            }
        }

        private void InitializeWindow()
        {
            Text = "VoltGuard — Laptop Battery Saver";
            ClientSize = new Size(940, 630);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.BgWindow;
            ForeColor = Theme.TextPrimary;
            Font = Theme.FontRegular(9f);
            Icon = _appIcon;
            DoubleBuffered = true;

            HandleCreated += delegate(object s, EventArgs e)
            {
                NativeMethods.EnableDarkTitleBar(Handle);
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startMinimized)
            {
                Hide();
                Opacity = 1;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_isExiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            if (_pollTimer != null)
            {
                _pollTimer.Stop();
                _pollTimer.Dispose();
            }

            try
            {
                _processGuard.ReleaseAll();
                _powerEngine.RestoreOriginalSettings();
            }
            catch { }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_currentTrayIcon != null)
            {
                _currentTrayIcon.Dispose();
                _currentTrayIcon = null;
            }
            if (_currentTrayHIcon != IntPtr.Zero)
            {
                NativeMethods.DestroyIcon(_currentTrayHIcon);
                _currentTrayHIcon = IntPtr.Zero;
            }

            base.OnFormClosing(e);
        }

        private void HideToTray()
        {
            Hide();
            ShowInTaskbar = false;
            if (_pollTimer != null) _pollTimer.Interval = 15000;
            if (!_hasShownTrayHint && _trayIcon != null)
            {
                _hasShownTrayHint = true;
                _trayIcon.ShowBalloonTip(2500, "VoltGuard is running quietly",
                    "Minimized to tray to save extra battery. Right-click the icon anytime to switch modes or exit.",
                    ToolTipIcon.Info);
            }
        }

        private void ShowFromTray()
        {
            ShowInTaskbar = true;
            Opacity = 1;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (_pollTimer != null) _pollTimer.Interval = 5000;
            RefreshTick(true);
        }

        // ===================== SIDEBAR =====================
        private void BuildSidebar()
        {
            _sidebar = new Panel();
            _sidebar.Location = new Point(0, 0);
            _sidebar.Size = new Size(192, 630);
            _sidebar.BackColor = Theme.BgSidebar;
            _sidebar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(p, 191, 0, 191, _sidebar.Height);
                }
            };
            Controls.Add(_sidebar);

            // Logo + Brand
            PictureBox picLogo = new PictureBox();
            picLogo.Location = new Point(16, 18);
            picLogo.Size = new Size(38, 38);
            picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            picLogo.BackColor = Theme.BgSidebar;
            try
            {
                if (_appIcon != null) picLogo.Image = _appIcon.ToBitmap();
            }
            catch { }
            _sidebar.Controls.Add(picLogo);

            Label lblBrand = new Label();
            lblBrand.Text = "VoltGuard";
            lblBrand.Font = Theme.FontBold(12.5f);
            lblBrand.ForeColor = Theme.TextPrimary;
            lblBrand.Location = new Point(60, 16);
            lblBrand.Size = new Size(122, 24);
            _sidebar.Controls.Add(lblBrand);

            Label lblTag = new Label();
            lblTag.Text = "BATTERY GUARD";
            lblTag.Font = Theme.FontBold(6.8f);
            lblTag.ForeColor = Theme.AccentEmeraldSoft;
            lblTag.Location = new Point(61, 40);
            lblTag.Size = new Size(120, 15);
            _sidebar.Controls.Add(lblTag);

            _navDash = AddNavButton("Dashboard", "⚡", 88, 0);
            _navApps = AddNavButton("Apps Guard", "🛡", 134, 1);
            _navHealth = AddNavButton("Health", "♥", 180, 2);
            _navSettings = AddNavButton("Settings", "⚙", 226, 3);

            // Bottom status chip
            _sideStatusCard = new RoundedCard();
            _sideStatusCard.Location = new Point(12, 514);
            _sideStatusCard.Size = new Size(168, 98);
            _sideStatusCard.FillColor = Color.FromArgb(20, 27, 36);
            _sideStatusCard.BorderColor = Theme.BorderSubtle;
            _sideStatusCard.CornerRadius = 10f;
            _sidebar.Controls.Add(_sideStatusCard);

            Label lblCap = new Label();
            lblCap.Text = "ACTIVE MODE";
            lblCap.Font = Theme.FontBold(6.8f);
            lblCap.ForeColor = Theme.TextMuted;
            lblCap.Location = new Point(12, 10);
            lblCap.Size = new Size(140, 14);
            lblCap.BackColor = _sideStatusCard.FillColor;
            _sideStatusCard.Controls.Add(lblCap);

            _lblSideMode = new Label();
            _lblSideMode.Text = "Normal";
            _lblSideMode.Font = Theme.FontBold(10.5f);
            _lblSideMode.ForeColor = Theme.AccentCyan;
            _lblSideMode.Location = new Point(12, 26);
            _lblSideMode.Size = new Size(144, 22);
            _lblSideMode.BackColor = _sideStatusCard.FillColor;
            _sideStatusCard.Controls.Add(_lblSideMode);

            _lblSideMeta = new Label();
            _lblSideMeta.Text = "Reading...";
            _lblSideMeta.Font = Theme.FontRegular(7.8f);
            _lblSideMeta.ForeColor = Theme.TextSecondary;
            _lblSideMeta.Location = new Point(12, 50);
            _lblSideMeta.Size = new Size(144, 18);
            _lblSideMeta.BackColor = _sideStatusCard.FillColor;
            _sideStatusCard.Controls.Add(_lblSideMeta);

            _lblSideFocus = new Label();
            _lblSideFocus.Text = "VoltGuard 1.0";
            _lblSideFocus.Font = Theme.FontRegular(7.3f);
            _lblSideFocus.ForeColor = Theme.TextMuted;
            _lblSideFocus.Location = new Point(12, 72);
            _lblSideFocus.Size = new Size(144, 16);
            _lblSideFocus.BackColor = _sideStatusCard.FillColor;
            _sideStatusCard.Controls.Add(_lblSideFocus);
        }

        private NavTabButton AddNavButton(string text, string glyph, int y, int tabIndex)
        {
            NavTabButton btn = new NavTabButton();
            btn.Text = text;
            btn.Glyph = glyph;
            btn.Location = new Point(8, y);
            btn.Size = new Size(176, 42);
            btn.Click += delegate(object s, EventArgs e) { SelectTab(tabIndex); };
            _sidebar.Controls.Add(btn);
            return btn;
        }

        private void SelectTab(int index)
        {
            _navDash.Selected = (index == 0);
            _navApps.Selected = (index == 1);
            _navHealth.Selected = (index == 2);
            _navSettings.Selected = (index == 3);

            _pageDash.Visible = (index == 0);
            _pageApps.Visible = (index == 1);
            _pageHealth.Visible = (index == 2);
            _pageSettings.Visible = (index == 3);

            if (index == 1) RefreshAppsListView();
        }

        private Panel CreatePagePanel()
        {
            Panel p = new Panel();
            p.Location = new Point(192, 0);
            p.Size = new Size(748, 630);
            p.BackColor = Theme.BgWindow;
            Controls.Add(p);
            return p;
        }

        private void AddPageHeader(Panel page, string title, string subtitle)
        {
            Label lt = new Label();
            lt.Text = title;
            lt.Font = Theme.FontBold(16f);
            lt.ForeColor = Theme.TextPrimary;
            lt.Location = new Point(22, 14);
            lt.Size = new Size(520, 30);
            page.Controls.Add(lt);

            Label ls = new Label();
            ls.Text = subtitle;
            ls.Font = Theme.FontRegular(8.8f);
            ls.ForeColor = Theme.TextSecondary;
            ls.Location = new Point(23, 44);
            ls.Size = new Size(640, 20);
            page.Controls.Add(ls);
        }

        // ===================== DASHBOARD PAGE =====================
        private void BuildDashboardPage()
        {
            _pageDash = CreatePagePanel();
            AddPageHeader(_pageDash, "Power Dashboard",
                "Control CPU limits, display refresh rate, and background apps while on battery.");

            _lblDashBadge = new Label();
            _lblDashBadge.Text = "CHECKING...";
            _lblDashBadge.Font = Theme.FontBold(7.6f);
            _lblDashBadge.ForeColor = Theme.AccentEmeraldSoft;
            _lblDashBadge.BackColor = Color.FromArgb(20, 44, 38);
            _lblDashBadge.TextAlign = ContentAlignment.MiddleCenter;
            _lblDashBadge.Location = new Point(594, 22);
            _lblDashBadge.Size = new Size(132, 26);
            _pageDash.Controls.Add(_lblDashBadge);

            // Hero Battery Gauge Card
            RoundedCard heroCard = new RoundedCard();
            heroCard.Location = new Point(22, 74);
            heroCard.Size = new Size(252, 256);
            _pageDash.Controls.Add(heroCard);

            _gauge = new BatteryGauge();
            _gauge.Location = new Point(31, 8);
            _gauge.Size = new Size(190, 190);
            heroCard.Controls.Add(_gauge);

            Label lblEtaCap = new Label();
            lblEtaCap.Text = "EST. TIME LEFT";
            lblEtaCap.Font = Theme.FontBold(6.7f);
            lblEtaCap.ForeColor = Theme.TextMuted;
            lblEtaCap.Location = new Point(16, 202);
            lblEtaCap.Size = new Size(106, 14);
            lblEtaCap.BackColor = heroCard.FillColor;
            lblEtaCap.TextAlign = ContentAlignment.MiddleCenter;
            heroCard.Controls.Add(lblEtaCap);

            _lblEtaVal = new Label();
            _lblEtaVal.Text = "--";
            _lblEtaVal.Font = Theme.FontBold(11.5f);
            _lblEtaVal.ForeColor = Theme.TextPrimary;
            _lblEtaVal.Location = new Point(16, 217);
            _lblEtaVal.Size = new Size(106, 24);
            _lblEtaVal.BackColor = heroCard.FillColor;
            _lblEtaVal.TextAlign = ContentAlignment.MiddleCenter;
            heroCard.Controls.Add(_lblEtaVal);

            Label lblHealthCap = new Label();
            lblHealthCap.Text = "BATTERY HEALTH";
            lblHealthCap.Font = Theme.FontBold(6.7f);
            lblHealthCap.ForeColor = Theme.TextMuted;
            lblHealthCap.Location = new Point(130, 202);
            lblHealthCap.Size = new Size(106, 14);
            lblHealthCap.BackColor = heroCard.FillColor;
            lblHealthCap.TextAlign = ContentAlignment.MiddleCenter;
            heroCard.Controls.Add(lblHealthCap);

            _lblHealthMiniVal = new Label();
            _lblHealthMiniVal.Text = "--";
            _lblHealthMiniVal.Font = Theme.FontBold(11.5f);
            _lblHealthMiniVal.ForeColor = Theme.AccentEmeraldSoft;
            _lblHealthMiniVal.Location = new Point(130, 217);
            _lblHealthMiniVal.Size = new Size(106, 24);
            _lblHealthMiniVal.BackColor = heroCard.FillColor;
            _lblHealthMiniVal.TextAlign = ContentAlignment.MiddleCenter;
            heroCard.Controls.Add(_lblHealthMiniVal);

            // 2x2 Profile Cards
            _cardNormal = MakeProfileCard(PowerProfile.Normal, "Normal",
                "Full performance. Restores your original Windows settings.",
                "Stock CPU  •  Native Hz", Theme.AccentCyan, 290, 74);
            _cardEco = MakeProfileCard(PowerProfile.Eco, "Balanced Eco",
                "Best daily battery life with zero noticeable lag.",
                "Boost Off  •  78%  •  60Hz", Theme.AccentEmerald, 515, 74);
            _cardDeep = MakeProfileCard(PowerProfile.Deep, "Deep Saver",
                "Extra hours for reading, coding & travel.",
                "55% • Auto MHz • 75% Cores", Theme.AccentAmber, 290, 209);
            _cardUltra = MakeProfileCard(PowerProfile.Ultra, "Ultra Saver",
                "Maximum runtime — parks cores & cuts animations.",
                "35% • Floor MHz • 50% Cores", Theme.AccentRed, 515, 209);

            // Live Power Draw Sparkline Card
            RoundedCard sparkCard = new RoundedCard();
            sparkCard.Location = new Point(22, 346);
            sparkCard.Size = new Size(386, 152);
            _pageDash.Controls.Add(sparkCard);

            _dashSpark = new SparklineChart();
            _dashSpark.Location = new Point(12, 10);
            _dashSpark.Size = new Size(362, 132);
            _dashSpark.Caption = "Live Power Draw (Watts)";
            sparkCard.Controls.Add(_dashSpark);

            // 3 Mini Live Stat Boxes
            _lblStatHz = CreateMiniStatCard(_pageDash, 22, 512, 121, 94, "REFRESH RATE");
            _lblStatEcoApps = CreateMiniStatCard(_pageDash, 154, 512, 121, 94, "ECOQOS APPS");
            _lblStatProtApps = CreateMiniStatCard(_pageDash, 287, 512, 121, 94, "PROTECTED");

            // Quick Guards Card
            RoundedCard guardCard = new RoundedCard();
            guardCard.Location = new Point(424, 346);
            guardCard.Size = new Size(302, 260);
            _pageDash.Controls.Add(guardCard);

            Label lblGT = new Label();
            lblGT.Text = "Smart Guards";
            lblGT.Font = Theme.FontBold(10.5f);
            lblGT.ForeColor = Theme.TextPrimary;
            lblGT.Location = new Point(16, 14);
            lblGT.Size = new Size(200, 22);
            lblGT.BackColor = guardCard.FillColor;
            guardCard.Controls.Add(lblGT);

            _togAutoSwitch = AddToggleRow(guardCard, "Auto-Switch on AC / Battery", 48, _settings.AutoSwitchOnPower,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.AutoSwitchOnPower = _togAutoSwitch.Checked; SyncSettingsUi(); Save(); } });
            _togEcoQos = AddToggleRow(guardCard, "EcoQoS Background Guard", 88, _settings.EnableEcoQosGuard,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.EnableEcoQosGuard = _togEcoQos.Checked; Save(); RefreshTick(true); } });
            _togRefresh60 = AddToggleRow(guardCard, "60Hz Refresh on Battery", 128, _settings.EnableRefreshRateSwitch,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.EnableRefreshRateSwitch = _togRefresh60.Checked; Save(); ReapplyCurrentProfile(); } });
            _togIdleDim = AddToggleRow(guardCard, "Smart Idle Screen Dim", 168, _settings.EnableIdleDim,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.EnableIdleDim = _togIdleDim.Checked; Save(); } });
            _togFocusPause = AddToggleRow(guardCard, "Pause for Calls / Fullscreen", 208, _settings.PauseOnFullscreenOrMedia,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.PauseOnFullscreenOrMedia = _togFocusPause.Checked; SyncSettingsUi(); Save(); } });
        }

        private ProfileCard MakeProfileCard(PowerProfile profile, string title, string subtitle, string specs, Color accent, int x, int y)
        {
            ProfileCard c = new ProfileCard();
            c.Profile = profile;
            c.Title = title;
            c.Subtitle = subtitle;
            c.Specs = specs;
            c.AccentColor = accent;
            c.Location = new Point(x, y);
            c.Size = new Size(211, 121);
            c.Click += delegate(object s, EventArgs e) { SwitchProfile(profile, true); };
            _pageDash.Controls.Add(c);
            return c;
        }

        private Label CreateMiniStatCard(Panel parent, int x, int y, int w, int h, string caption)
        {
            RoundedCard rc = new RoundedCard();
            rc.Location = new Point(x, y);
            rc.Size = new Size(w, h);
            rc.CornerRadius = 10f;
            parent.Controls.Add(rc);

            Label lc = new Label();
            lc.Text = caption;
            lc.Font = Theme.FontBold(6.6f);
            lc.ForeColor = Theme.TextMuted;
            lc.Location = new Point(8, 16);
            lc.Size = new Size(w - 16, 16);
            lc.BackColor = rc.FillColor;
            lc.TextAlign = ContentAlignment.MiddleCenter;
            rc.Controls.Add(lc);

            Label lv = new Label();
            lv.Text = "--";
            lv.Font = Theme.FontBold(16f);
            lv.ForeColor = Theme.TextPrimary;
            lv.Location = new Point(6, 38);
            lv.Size = new Size(w - 12, 36);
            lv.BackColor = rc.FillColor;
            lv.TextAlign = ContentAlignment.MiddleCenter;
            rc.Controls.Add(lv);
            return lv;
        }

        private ModernToggle AddToggleRow(Control parent, string label, int y, bool initial, EventHandler onChanged)
        {
            Label lbl = new Label();
            lbl.Text = label;
            lbl.Font = Theme.FontRegular(8.9f);
            lbl.ForeColor = Theme.TextSecondary;
            lbl.Location = new Point(16, y + 2);
            lbl.Size = new Size(parent.Width - 82, 22);
            lbl.BackColor = (parent is RoundedCard) ? ((RoundedCard)parent).FillColor : parent.BackColor;
            parent.Controls.Add(lbl);

            ModernToggle tog = new ModernToggle();
            tog.Location = new Point(parent.Width - 60, y);
            tog.Checked = initial;
            tog.CheckedChanged += onChanged;
            parent.Controls.Add(tog);
            return tog;
        }

        // ===================== APPS GUARD PAGE =====================
        private void BuildAppsGuardPage()
        {
            _pageApps = CreatePagePanel();
            AddPageHeader(_pageApps, "Apps Guard",
                "Moves idle background apps to efficiency cores. Active windows, calls, and media stay untouched.");

            _txtAppSearch = new TextBox();
            _txtAppSearch.Location = new Point(22, 76);
            _txtAppSearch.Size = new Size(215, 28);
            _txtAppSearch.BackColor = Theme.BgInput;
            _txtAppSearch.ForeColor = Theme.TextPrimary;
            _txtAppSearch.BorderStyle = BorderStyle.FixedSingle;
            _txtAppSearch.Font = Theme.FontRegular(9.2f);
            _txtAppSearch.TextChanged += delegate(object s, EventArgs e) { RefreshAppsListView(); };
            _pageApps.Controls.Add(_txtAppSearch);

            _btnToggleWhitelist = new ModernButton();
            _btnToggleWhitelist.Text = "Protect / Unprotect";
            _btnToggleWhitelist.IsPrimary = true;
            _btnToggleWhitelist.Location = new Point(248, 72);
            _btnToggleWhitelist.Size = new Size(148, 32);
            _btnToggleWhitelist.Click += OnToggleWhitelistClick;
            _pageApps.Controls.Add(_btnToggleWhitelist);

            ModernButton btnRef = new ModernButton();
            btnRef.Text = "Refresh";
            btnRef.Location = new Point(406, 72);
            btnRef.Size = new Size(88, 32);
            btnRef.Click += delegate(object s, EventArgs e) { RefreshTick(true); RefreshAppsListView(); };
            _pageApps.Controls.Add(btnRef);

            _lblAppsSummary = new Label();
            _lblAppsSummary.Text = "0 Guarded  •  0 Protected";
            _lblAppsSummary.Font = Theme.FontSemiBold(8.5f);
            _lblAppsSummary.ForeColor = Theme.AccentEmeraldSoft;
            _lblAppsSummary.Location = new Point(504, 77);
            _lblAppsSummary.Size = new Size(222, 22);
            _lblAppsSummary.TextAlign = ContentAlignment.MiddleRight;
            _pageApps.Controls.Add(_lblAppsSummary);

            RoundedCard listCard = new RoundedCard();
            listCard.Location = new Point(22, 118);
            listCard.Size = new Size(704, 488);
            _pageApps.Controls.Add(listCard);

            _lvApps = new ListView();
            _lvApps.Location = new Point(10, 10);
            _lvApps.Size = new Size(684, 468);
            _lvApps.View = View.Details;
            _lvApps.FullRowSelect = true;
            _lvApps.MultiSelect = false;
            _lvApps.HideSelection = false;
            _lvApps.BackColor = Theme.BgCard;
            _lvApps.ForeColor = Theme.TextPrimary;
            _lvApps.BorderStyle = BorderStyle.None;
            _lvApps.OwnerDraw = true;
            _lvApps.Font = Theme.FontRegular(8.9f);

            _lvApps.Columns.Add("Application", 150);
            _lvApps.Columns.Add("Window Title", 252);
            _lvApps.Columns.Add("CPU %", 70, HorizontalAlignment.Right);
            _lvApps.Columns.Add("RAM MB", 76, HorizontalAlignment.Right);
            _lvApps.Columns.Add("Status", 118);

            _lvApps.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 25, 34)))
                {
                    e.Graphics.FillRectangle(b, e.Bounds);
                }
                using (Pen p = new Pen(Theme.BorderSubtle))
                {
                    e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                }
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Theme.FontBold(8.2f),
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height),
                    Theme.TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };
            _lvApps.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { e.DrawDefault = false; };
            _lvApps.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
            {
                Color bg = e.Item.Selected
                    ? Color.FromArgb(30, 56, 52)
                    : (e.ItemIndex % 2 == 0 ? Theme.BgCard : Color.FromArgb(20, 27, 36));
                using (SolidBrush b = new SolidBrush(bg))
                {
                    e.Graphics.FillRectangle(b, e.Bounds);
                }
                Color fg = Theme.TextPrimary;
                if (e.ColumnIndex == 4)
                {
                    string st = e.SubItem.Text;
                    if (st == "EcoQoS Guard") fg = Theme.AccentEmeraldSoft;
                    else if (st == "Active Window") fg = Theme.AccentCyan;
                    else if (st == "Whitelisted" || st == "Essential App" || st == "Playing Audio") fg = Theme.AccentAmber;
                    else fg = Theme.TextSecondary;
                }
                else if (e.ColumnIndex == 1)
                {
                    fg = Theme.TextSecondary;
                }

                TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    ((e.ColumnIndex == 2 || e.ColumnIndex == 3) ? TextFormatFlags.Right : TextFormatFlags.Left);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text,
                    e.ColumnIndex == 0 || e.ColumnIndex == 4 ? Theme.FontSemiBold(8.6f) : Theme.FontRegular(8.6f),
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height),
                    fg, flags);
            };
            listCard.Controls.Add(_lvApps);
        }

        private void OnToggleWhitelistClick(object sender, EventArgs e)
        {
            if (_lvApps.SelectedItems.Count == 0)
            {
                MessageBox.Show("Select an app from the list first to protect or unprotect it.",
                    "VoltGuard", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string appName = _lvApps.SelectedItems[0].Text;
            if (string.IsNullOrEmpty(appName)) return;

            int idx = _settings.WhitelistedApps.FindIndex(delegate(string x)
            {
                return string.Equals(x, appName, StringComparison.OrdinalIgnoreCase);
            });
            if (idx >= 0)
            {
                _settings.WhitelistedApps.RemoveAt(idx);
            }
            else
            {
                _settings.WhitelistedApps.Add(appName);
            }
            Save();
            RefreshTick(true);
            RefreshAppsListView();
        }

        private void RefreshAppsListView()
        {
            if (_lvApps == null) return;
            string filter = _txtAppSearch != null ? _txtAppSearch.Text.Trim() : "";
            string selectedName = _lvApps.SelectedItems.Count > 0 ? _lvApps.SelectedItems[0].Text : "";

            _lvApps.BeginUpdate();
            _lvApps.Items.Clear();

            for (int i = 0; i < _lastApps.Count; i++)
            {
                AppGuardItem a = _lastApps[i];
                if (!string.IsNullOrEmpty(filter))
                {
                    bool match = a.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (!string.IsNullOrEmpty(a.WindowTitle) && a.WindowTitle.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!match) continue;
                }

                ListViewItem lvi = new ListViewItem(a.Name);
                lvi.SubItems.Add(string.IsNullOrEmpty(a.WindowTitle) ? "Background Process" : a.WindowTitle);
                lvi.SubItems.Add(string.Format("{0:0.0}", a.CpuPercent));
                lvi.SubItems.Add(string.Format("{0:0.0}", a.MemoryMb));
                lvi.SubItems.Add(a.Status);
                if (!string.IsNullOrEmpty(selectedName) && string.Equals(a.Name, selectedName, StringComparison.OrdinalIgnoreCase))
                {
                    lvi.Selected = true;
                }
                _lvApps.Items.Add(lvi);
            }
            _lvApps.EndUpdate();

            _lblAppsSummary.Text = string.Format("{0} Guarded  •  {1} Protected",
                _processGuard.ThrottledCount, _processGuard.ProtectedCount);
        }

        // ===================== HEALTH PAGE =====================
        private void BuildHealthPage()
        {
            _pageHealth = CreatePagePanel();
            AddPageHeader(_pageHealth, "Battery Health & Report",
                "Live hardware battery info, power history, and official Windows battery report.");

            _lblHHealth = CreateKpiCard(_pageHealth, 22, 74, 167, 94, "BATTERY HEALTH", Theme.AccentEmeraldSoft, out _lblHHealthSub);
            _lblHCap = CreateKpiCard(_pageHealth, 201, 74, 167, 94, "FULL / DESIGN", Theme.TextPrimary, out _lblHCapSub);
            _lblHCycles = CreateKpiCard(_pageHealth, 380, 74, 167, 94, "CYCLES / VOLT", Theme.AccentCyan, out _lblHCyclesSub);
            _lblHSaved = CreateKpiCard(_pageHealth, 559, 74, 167, 94, "EXTRA TIME SAVED", Theme.AccentAmber, out _lblHSavedSub);

            // Large Sparkline Card
            RoundedCard bigSparkCard = new RoundedCard();
            bigSparkCard.Location = new Point(22, 184);
            bigSparkCard.Size = new Size(704, 212);
            _pageHealth.Controls.Add(bigSparkCard);

            _healthSpark = new SparklineChart();
            _healthSpark.Location = new Point(16, 12);
            _healthSpark.Size = new Size(672, 168);
            _healthSpark.Caption = "Discharge / Charge Power History (Watts)   —   Dashed blue = Normal baseline";
            bigSparkCard.Controls.Add(_healthSpark);

            _lblBaselineNote = new Label();
            _lblBaselineNote.Text = "Switch between Normal and Eco on battery so VoltGuard can measure your laptop's real wattage savings.";
            _lblBaselineNote.Font = Theme.FontRegular(8.0f);
            _lblBaselineNote.ForeColor = Theme.TextMuted;
            _lblBaselineNote.Location = new Point(20, 184);
            _lblBaselineNote.Size = new Size(664, 18);
            _lblBaselineNote.BackColor = bigSparkCard.FillColor;
            bigSparkCard.Controls.Add(_lblBaselineNote);

            // Longevity Tips + Report Button Card
            RoundedCard tipsCard = new RoundedCard();
            tipsCard.Location = new Point(22, 412);
            tipsCard.Size = new Size(704, 194);
            _pageHealth.Controls.Add(tipsCard);

            Label lblTipHead = new Label();
            lblTipHead.Text = "Long-Term Battery Lifespan Guide";
            lblTipHead.Font = Theme.FontBold(11f);
            lblTipHead.ForeColor = Theme.TextPrimary;
            lblTipHead.Location = new Point(20, 16);
            lblTipHead.Size = new Size(340, 24);
            lblTipHead.BackColor = tipsCard.FillColor;
            tipsCard.Controls.Add(lblTipHead);

            string tips =
                "•  Keep battery between 20% and 80% when possible — VoltGuard alerts you gently at both thresholds.\n" +
                "•  Avoid heat buildup: disabling Turbo Boost spikes in Eco/Deep keeps your laptop cooler and slows cell wear.\n" +
                "•  For a hard 80% charging stop while plugged in, enable your OEM firmware limit (Lenovo Vantage,\n" +
                "    MyASUS, Dell Power Manager, or HP BIOS). Generic Windows apps cannot override motherboard EC chips safely.";

            Label lblTips = new Label();
            lblTips.Text = tips;
            lblTips.Font = Theme.FontRegular(8.8f);
            lblTips.ForeColor = Theme.TextSecondary;
            lblTips.Location = new Point(20, 46);
            lblTips.Size = new Size(664, 88);
            lblTips.BackColor = tipsCard.FillColor;
            tipsCard.Controls.Add(lblTips);

            ModernButton btnReport = new ModernButton();
            btnReport.Text = "Open Windows Battery Report";
            btnReport.IsPrimary = true;
            btnReport.Location = new Point(20, 140);
            btnReport.Size = new Size(228, 36);
            btnReport.Click += OnOpenBatteryReport;
            tipsCard.Controls.Add(btnReport);

            Label lblRepNote = new Label();
            lblRepNote.Text = "Generates official hardware history via powercfg /batteryreport and opens it in your browser.";
            lblRepNote.Font = Theme.FontRegular(8.0f);
            lblRepNote.ForeColor = Theme.TextMuted;
            lblRepNote.Location = new Point(260, 148);
            lblRepNote.Size = new Size(424, 22);
            lblRepNote.BackColor = tipsCard.FillColor;
            tipsCard.Controls.Add(lblRepNote);
        }

        private Label CreateKpiCard(Panel parent, int x, int y, int w, int h, string caption, Color valColor, out Label subOut)
        {
            RoundedCard c = new RoundedCard();
            c.Location = new Point(x, y);
            c.Size = new Size(w, h);
            parent.Controls.Add(c);

            Label lc = new Label();
            lc.Text = caption;
            lc.Font = Theme.FontBold(6.8f);
            lc.ForeColor = Theme.TextMuted;
            lc.Location = new Point(12, 12);
            lc.Size = new Size(w - 24, 16);
            lc.BackColor = c.FillColor;
            c.Controls.Add(lc);

            Label lv = new Label();
            lv.Text = "--";
            lv.Font = Theme.FontBold(16.5f);
            lv.ForeColor = valColor;
            lv.Location = new Point(12, 30);
            lv.Size = new Size(w - 24, 34);
            lv.BackColor = c.FillColor;
            c.Controls.Add(lv);

            subOut = new Label();
            subOut.Text = "";
            subOut.Font = Theme.FontRegular(7.8f);
            subOut.ForeColor = Theme.TextSecondary;
            subOut.Location = new Point(12, 66);
            subOut.Size = new Size(w - 24, 18);
            subOut.BackColor = c.FillColor;
            c.Controls.Add(subOut);

            return lv;
        }

        private void OnOpenBatteryReport(object sender, EventArgs e)
        {
            string path = _powerEngine.GenerateWindowsBatteryReport();
            if (!string.IsNullOrEmpty(path))
            {
                try
                {
                    Process.Start(path);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Report created at:\n" + path + "\n\nOpen error: " + ex.Message,
                        "VoltGuard", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            else
            {
                MessageBox.Show("Could not generate a battery report on this device.\n(Desktop PCs without a battery are not supported.)",
                    "VoltGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ===================== SETTINGS PAGE =====================
        private void BuildSettingsPage()
        {
            _pageSettings = CreatePagePanel();
            AddPageHeader(_pageSettings, "Settings",
                "Plugged-in (AC) Windows power settings are never altered. All changes restore cleanly on exit.");

            // Left Column: Automation
            RoundedCard leftCard = new RoundedCard();
            leftCard.Location = new Point(22, 74);
            leftCard.Size = new Size(344, 444);
            _pageSettings.Controls.Add(leftCard);

            AddCardHeading(leftCard, "Automation & Protection", 16);

            _sTogStartup = AddToggleRow(leftCard, "Start with Windows", 48, _settings.StartWithWindows,
                delegate(object s, EventArgs e)
                {
                    if (_loadingUi) return;
                    _settings.StartWithWindows = _sTogStartup.Checked;
                    SettingsStore.SetStartWithWindows(_settings.StartWithWindows, Application.ExecutablePath);
                    Save();
                });

            _sTogStartMin = AddToggleRow(leftCard, "Start minimized to tray", 88, _settings.StartMinimized,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.StartMinimized = _sTogStartMin.Checked; Save(); } });

            _sTogAutoSwitch = AddToggleRow(leftCard, "Auto-switch on AC / Battery", 128, _settings.AutoSwitchOnPower,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.AutoSwitchOnPower = _sTogAutoSwitch.Checked; SyncSettingsUi(); Save(); } });

            _sTogAutoUltra = AddToggleRow(leftCard, "Auto-switch to Ultra on low battery", 168, _settings.AutoUltraEnabled,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.AutoUltraEnabled = _sTogAutoUltra.Checked; Save(); } });

            _sTogAlerts = AddToggleRow(leftCard, "Charge reminder alerts (20% / 80%)", 208, _settings.ChargeAlertsEnabled,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.ChargeAlertsEnabled = _sTogAlerts.Checked; Save(); } });

            _sTogFocusPause = AddToggleRow(leftCard, "Pause on calls / fullscreen / media", 248, _settings.PauseOnFullscreenOrMedia,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.PauseOnFullscreenOrMedia = _sTogFocusPause.Checked; SyncSettingsUi(); Save(); } });

            _sTogVisualCut = AddToggleRow(leftCard, "Disable transparency (Deep / Ultra)", 288, _settings.EnableVisualEffectsCut,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.EnableVisualEffectsCut = _sTogVisualCut.Checked; Save(); ReapplyCurrentProfile(); } });

            Label lblDef = new Label();
            lblDef.Text = "Default Battery Profile";
            lblDef.Font = Theme.FontRegular(8.9f);
            lblDef.ForeColor = Theme.TextSecondary;
            lblDef.Location = new Point(16, 338);
            lblDef.Size = new Size(170, 22);
            lblDef.BackColor = leftCard.FillColor;
            leftCard.Controls.Add(lblDef);

            _sCmbDefaultBat = new ComboBox();
            _sCmbDefaultBat.DropDownStyle = ComboBoxStyle.DropDownList;
            _sCmbDefaultBat.FlatStyle = FlatStyle.Flat;
            _sCmbDefaultBat.Items.AddRange(new object[] { "Eco", "Deep", "Ultra" });
            _sCmbDefaultBat.SelectedItem = _settings.DefaultBatteryProfile;
            _sCmbDefaultBat.Location = new Point(214, 335);
            _sCmbDefaultBat.Size = new Size(112, 26);
            _sCmbDefaultBat.BackColor = Theme.BgInput;
            _sCmbDefaultBat.ForeColor = Theme.TextPrimary;
            _sCmbDefaultBat.SelectedIndexChanged += delegate(object s, EventArgs e)
            {
                if (_loadingUi || _sCmbDefaultBat.SelectedItem == null) return;
                _settings.DefaultBatteryProfile = _sCmbDefaultBat.SelectedItem.ToString();
                Save();
            };
            leftCard.Controls.Add(_sCmbDefaultBat);

            _sNumUltraPct = AddNumericRow(leftCard, "Auto-Ultra threshold (%)", 382, 5, 50, _settings.AutoUltraPercent,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.AutoUltraPercent = (int)_sNumUltraPct.Value; Save(); } });

            // Right Column: Display & Thresholds
            RoundedCard rightCard = new RoundedCard();
            rightCard.Location = new Point(382, 74);
            rightCard.Size = new Size(344, 444);
            _pageSettings.Controls.Add(rightCard);

            AddCardHeading(rightCard, "Display Caps & Thresholds", 16);

            _sNumIdleSec = AddNumericRow(rightCard, "Idle screen dim after (seconds)", 54, 15, 600, _settings.IdleDimSeconds,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.IdleDimSeconds = (int)_sNumIdleSec.Value; Save(); } });

            _sNumBrightEco = AddNumericRow(rightCard, "Eco brightness cap (%)", 100, 15, 100, _settings.BrightnessEco,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.BrightnessEco = (int)_sNumBrightEco.Value; Save(); } });

            _sNumBrightDeep = AddNumericRow(rightCard, "Deep Saver brightness cap (%)", 146, 10, 100, _settings.BrightnessDeep,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.BrightnessDeep = (int)_sNumBrightDeep.Value; Save(); } });

            _sNumBrightUltra = AddNumericRow(rightCard, "Ultra brightness cap (%)", 192, 5, 100, _settings.BrightnessUltra,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.BrightnessUltra = (int)_sNumBrightUltra.Value; Save(); } });

            _sNumAlertLow = AddNumericRow(rightCard, "Low battery alert (%)", 238, 5, 40, _settings.LowChargeAlertPercent,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.LowChargeAlertPercent = (int)_sNumAlertLow.Value; Save(); } });

            _sNumAlertHigh = AddNumericRow(rightCard, "Unplug charger alert (%)", 284, 50, 100, _settings.HighChargeAlertPercent,
                delegate(object s, EventArgs e) { if (!_loadingUi) { _settings.HighChargeAlertPercent = (int)_sNumAlertHigh.Value; Save(); } });

            Label lblSafetyNote = new Label();
            lblSafetyNote.Text = "Safety Note:\nBrightness caps only lower brightness — VoltGuard never blinds you by raising a dimmer screen. All original settings are snapshotted to disk before changes.";
            lblSafetyNote.Font = Theme.FontRegular(8.1f);
            lblSafetyNote.ForeColor = Theme.TextMuted;
            lblSafetyNote.Location = new Point(16, 344);
            lblSafetyNote.Size = new Size(310, 80);
            lblSafetyNote.BackColor = rightCard.FillColor;
            rightCard.Controls.Add(lblSafetyNote);

            // Bottom Maintenance Bar
            RoundedCard maintCard = new RoundedCard();
            maintCard.Location = new Point(22, 532);
            maintCard.Size = new Size(704, 74);
            _pageSettings.Controls.Add(maintCard);

            ModernButton btnRestore = new ModernButton();
            btnRestore.Text = "Restore Windows Defaults";
            btnRestore.IsPrimary = true;
            btnRestore.Location = new Point(16, 20);
            btnRestore.Size = new Size(192, 34);
            btnRestore.Click += delegate(object s, EventArgs e)
            {
                SwitchProfile(PowerProfile.Normal, true);
                _lblRestoreNotice.Text = "✓ Original Windows settings restored.";
            };
            maintCard.Controls.Add(btnRestore);

            ModernButton btnFolder = new ModernButton();
            btnFolder.Text = "Open Data Folder";
            btnFolder.Location = new Point(220, 20);
            btnFolder.Size = new Size(138, 34);
            btnFolder.Click += delegate(object s, EventArgs e)
            {
                try
                {
                    if (!Directory.Exists(SettingsStore.DataDir)) Directory.CreateDirectory(SettingsStore.DataDir);
                    Process.Start("explorer.exe", SettingsStore.DataDir);
                }
                catch { }
            };
            maintCard.Controls.Add(btnFolder);

            ModernButton btnExit = new ModernButton();
            btnExit.Text = "Exit & Restore";
            btnExit.ButtonColor = Color.FromArgb(60, 28, 32);
            btnExit.HoverColor = Color.FromArgb(88, 36, 42);
            btnExit.BorderColor = Color.FromArgb(140, 62, 68);
            btnExit.Location = new Point(564, 20);
            btnExit.Size = new Size(124, 34);
            btnExit.Click += delegate(object s, EventArgs e) { ExitAndRestore(); };
            maintCard.Controls.Add(btnExit);

            _lblRestoreNotice = new Label();
            _lblRestoreNotice.Text = "VoltGuard 1.0  •  MIT License";
            _lblRestoreNotice.Font = Theme.FontRegular(7.9f);
            _lblRestoreNotice.ForeColor = Theme.TextMuted;
            _lblRestoreNotice.Location = new Point(368, 27);
            _lblRestoreNotice.Size = new Size(190, 20);
            _lblRestoreNotice.BackColor = maintCard.FillColor;
            maintCard.Controls.Add(_lblRestoreNotice);
        }

        private void AddCardHeading(RoundedCard card, string text, int y)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = Theme.FontBold(10.5f);
            lbl.ForeColor = Theme.TextPrimary;
            lbl.Location = new Point(16, y);
            lbl.Size = new Size(card.Width - 32, 22);
            lbl.BackColor = card.FillColor;
            card.Controls.Add(lbl);
        }

        private NumericUpDown AddNumericRow(RoundedCard parent, string label, int y, int min, int max, int value, EventHandler onChanged)
        {
            Label lbl = new Label();
            lbl.Text = label;
            lbl.Font = Theme.FontRegular(8.9f);
            lbl.ForeColor = Theme.TextSecondary;
            lbl.Location = new Point(16, y + 3);
            lbl.Size = new Size(parent.Width - 110, 22);
            lbl.BackColor = parent.FillColor;
            parent.Controls.Add(lbl);

            NumericUpDown nud = new NumericUpDown();
            nud.Minimum = min;
            nud.Maximum = max;
            nud.Value = Math.Max(min, Math.Min(max, value));
            nud.Location = new Point(parent.Width - 88, y);
            nud.Size = new Size(70, 26);
            nud.BackColor = Theme.BgInput;
            nud.ForeColor = Theme.TextPrimary;
            nud.BorderStyle = BorderStyle.FixedSingle;
            nud.ValueChanged += onChanged;
            parent.Controls.Add(nud);
            return nud;
        }

        private void SyncSettingsUi()
        {
            _loadingUi = true;
            _togAutoSwitch.Checked = _settings.AutoSwitchOnPower;
            _sTogAutoSwitch.Checked = _settings.AutoSwitchOnPower;
            _togFocusPause.Checked = _settings.PauseOnFullscreenOrMedia;
            _sTogFocusPause.Checked = _settings.PauseOnFullscreenOrMedia;
            _loadingUi = false;
        }

        // ===================== SYSTEM TRAY =====================
        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.BackColor = Theme.BgCard;
            _trayMenu.ForeColor = Theme.TextPrimary;

            ToolStripMenuItem miOpen = new ToolStripMenuItem("Open VoltGuard Dashboard");
            miOpen.Font = Theme.FontBold(9f);
            miOpen.Click += delegate(object s, EventArgs e) { ShowFromTray(); };
            _trayMenu.Items.Add(miOpen);

            _trayMenu.Items.Add(new ToolStripSeparator());

            _miNormal = new ToolStripMenuItem("Normal (Full Performance)");
            _miNormal.Click += delegate(object s, EventArgs e) { SwitchProfile(PowerProfile.Normal, true); };
            _miEco = new ToolStripMenuItem("Balanced Eco");
            _miEco.Click += delegate(object s, EventArgs e) { SwitchProfile(PowerProfile.Eco, true); };
            _miDeep = new ToolStripMenuItem("Deep Saver");
            _miDeep.Click += delegate(object s, EventArgs e) { SwitchProfile(PowerProfile.Deep, true); };
            _miUltra = new ToolStripMenuItem("Ultra Emergency");
            _miUltra.Click += delegate(object s, EventArgs e) { SwitchProfile(PowerProfile.Ultra, true); };

            _trayMenu.Items.Add(_miNormal);
            _trayMenu.Items.Add(_miEco);
            _trayMenu.Items.Add(_miDeep);
            _trayMenu.Items.Add(_miUltra);

            _trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miRestore = new ToolStripMenuItem("Restore Windows Defaults");
            miRestore.Click += delegate(object s, EventArgs e) { SwitchProfile(PowerProfile.Normal, true); };
            _trayMenu.Items.Add(miRestore);

            ToolStripMenuItem miExit = new ToolStripMenuItem("Exit && Restore");
            miExit.Click += delegate(object s, EventArgs e) { ExitAndRestore(); };
            _trayMenu.Items.Add(miExit);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _appIcon;
            _trayIcon.Text = "VoltGuard";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (Visible) HideToTray();
                    else ShowFromTray();
                }
            };
        }

        private void UpdateDynamicTrayIcon()
        {
            if (_trayIcon == null) return;
            try
            {
                int pctKey = _lastReading.HasBattery ? _lastReading.Percent : -1;
                if (pctKey == _lastTrayPct && _activeProfile == _lastTrayProfile && _lastReading.OnAcPower == _lastTrayAc)
                {
                    return;
                }
                _lastTrayPct = pctKey;
                _lastTrayProfile = _activeProfile;
                _lastTrayAc = _lastReading.OnAcPower;

                using (Bitmap bmp = new Bitmap(32, 32))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);

                    Color accent = Theme.GetProfileColor(_activeProfile);
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(14, 20, 28)))
                    {
                        g.FillEllipse(bg, 1, 1, 30, 30);
                    }
                    using (Pen ring = new Pen(accent, 3.2f))
                    {
                        g.DrawEllipse(ring, 2.5f, 2.5f, 27, 27);
                    }

                    string txt = _lastReading.HasBattery
                        ? (_lastReading.Percent >= 100 ? "F" : _lastReading.Percent.ToString())
                        : "AC";
                    float pxSize = txt.Length >= 2 ? 12.5f : 15f;
                    using (Font f = new Font("Segoe UI", pxSize, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (StringFormat sf = new StringFormat())
                    using (SolidBrush tb = new SolidBrush(Color.White))
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(txt, f, tb, new RectangleF(0, 0.5f, 32, 32), sf);
                    }

                    IntPtr newHIcon = bmp.GetHicon();
                    Icon newIc = Icon.FromHandle(newHIcon);
                    _trayIcon.Icon = newIc;

                    if (_currentTrayIcon != null)
                    {
                        _currentTrayIcon.Dispose();
                    }
                    if (_currentTrayHIcon != IntPtr.Zero)
                    {
                        NativeMethods.DestroyIcon(_currentTrayHIcon);
                    }
                    _currentTrayIcon = newIc;
                    _currentTrayHIcon = newHIcon;
                }

                string tip = string.Format("VoltGuard • {0} • {1}",
                    ProfileHelper.ToDisplayName(_activeProfile),
                    _lastReading.HasBattery ? (_lastReading.Percent + "%") : "AC");
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _trayIcon.Text = tip;

                _miNormal.Checked = (_activeProfile == PowerProfile.Normal);
                _miEco.Checked = (_activeProfile == PowerProfile.Eco);
                _miDeep.Checked = (_activeProfile == PowerProfile.Deep);
                _miUltra.Checked = (_activeProfile == PowerProfile.Ultra);
            }
            catch { }
        }

        // ===================== CORE LOOP & SWITCHING =====================
        private void ApplyInitialProfile()
        {
            if (_settings.AutoSwitchOnPower)
            {
                if (_lastReading.HasBattery && !_lastReading.OnAcPower)
                {
                    PowerProfile target = ProfileHelper.Parse(_settings.DefaultBatteryProfile);
                    if (_settings.AutoUltraEnabled && _lastReading.Percent <= _settings.AutoUltraPercent)
                    {
                        target = PowerProfile.Ultra;
                    }
                    SwitchProfile(target, false);
                }
                else
                {
                    SwitchProfile(PowerProfile.Normal, false);
                }
            }
            else
            {
                SwitchProfile(ProfileHelper.Parse(_settings.ActiveProfile), false);
            }
        }

        private void ReapplyCurrentProfile()
        {
            _powerEngine.ApplyProfile(_activeProfile, _settings, _lastReading.OnAcPower);
            RefreshAllUi();
        }

        private void SwitchProfile(PowerProfile profile, bool saveChoice)
        {
            _activeProfile = profile;
            _batteryMonitor.OnProfileChanged();
            if (saveChoice)
            {
                _settings.ActiveProfile = ProfileHelper.ToKey(profile);
                Save();
            }
            _powerEngine.ApplyProfile(profile, _settings, _lastReading.OnAcPower);
            RefreshTick(true);
            RefreshAllUi();
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            _tickCount++;
            bool runProcessScan = (_tickCount % 2 == 0);
            RefreshTick(runProcessScan);
        }

        private void RefreshTick(bool scanProcesses)
        {
            try
            {
                _lastReading = _batteryMonitor.Read(_activeProfile);

                // Detect AC plug/unplug transition
                if (_lastOnAcPower.HasValue && _lastOnAcPower.Value != _lastReading.OnAcPower)
                {
                    _lastOnAcPower = _lastReading.OnAcPower;
                    _alertedHigh80 = false;
                    _alertedLow20 = false;

                    if (_settings.AutoSwitchOnPower)
                    {
                        if (_lastReading.OnAcPower)
                        {
                            SwitchProfile(PowerProfile.Normal, false);
                        }
                        else
                        {
                            PowerProfile target = ProfileHelper.Parse(_settings.DefaultBatteryProfile);
                            if (_settings.AutoUltraEnabled && _lastReading.Percent <= _settings.AutoUltraPercent)
                                target = PowerProfile.Ultra;
                            SwitchProfile(target, false);
                        }
                        return;
                    }
                }
                _lastOnAcPower = _lastReading.OnAcPower;

                // Auto-Ultra on low battery
                if (_lastReading.HasBattery && !_lastReading.OnAcPower &&
                    _settings.AutoUltraEnabled && _activeProfile != PowerProfile.Ultra &&
                    _lastReading.Percent > 0 && _lastReading.Percent <= _settings.AutoUltraPercent)
                {
                    SwitchProfile(PowerProfile.Ultra, false);
                    if (_trayIcon != null)
                    {
                        _trayIcon.ShowBalloonTip(3000, "VoltGuard Ultra Emergency",
                            string.Format("Battery hit {0}%. Switched to Ultra mode to maximize remaining time.", _lastReading.Percent),
                            ToolTipIcon.Warning);
                    }
                    return;
                }

                // Gentle battery lifespan alerts (20% / 80%)
                if (_settings.ChargeAlertsEnabled && _lastReading.HasBattery && _trayIcon != null)
                {
                    if (_lastReading.IsCharging && _lastReading.Percent >= _settings.HighChargeAlertPercent && !_alertedHigh80)
                    {
                        _alertedHigh80 = true;
                        _trayIcon.ShowBalloonTip(3500, "Battery Lifespan Tip",
                            string.Format("Battery reached {0}%. Unplugging helps slow long-term battery wear.", _lastReading.Percent),
                            ToolTipIcon.Info);
                    }
                    else if (!_lastReading.OnAcPower && _lastReading.Percent <= _settings.LowChargeAlertPercent && !_alertedLow20)
                    {
                        _alertedLow20 = true;
                        _trayIcon.ShowBalloonTip(3500, "Low Battery Reminder",
                            string.Format("Battery is at {0}%. Plug in soon to avoid deep discharge.", _lastReading.Percent),
                            ToolTipIcon.Warning);
                    }
                }

                // Idle dimming & focus guard check
                _powerEngine.UpdateSmartIdleAndFocus(_activeProfile, _settings, _lastReading.OnAcPower);

                // Foreground-aware EcoQoS guard scan
                if (scanProcesses)
                {
                    bool audioActive = _settings.PauseOnFullscreenOrMedia && (NativeMethods.GetSystemAudioPeak() > 0.008f);
                    _lastApps = _processGuard.ScanAndApply(_activeProfile, _settings, _lastReading.OnAcPower, audioActive);
                }

                UpdateDynamicTrayIcon();
                if (Visible)
                {
                    RefreshAllUi();
                    if (_pageApps.Visible && scanProcesses) RefreshAppsListView();
                }
            }
            catch (Exception ex)
            {
                SettingsStore.Log("Tick error: " + ex.Message);
            }
        }

        private void RefreshAllUi()
        {
            Color pColor = Theme.GetProfileColor(_activeProfile);

            // Profile card highlights
            _cardNormal.Selected = (_activeProfile == PowerProfile.Normal);
            _cardEco.Selected = (_activeProfile == PowerProfile.Eco);
            _cardDeep.Selected = (_activeProfile == PowerProfile.Deep);
            _cardUltra.Selected = (_activeProfile == PowerProfile.Ultra);

            // Sidebar chip
            _lblSideMode.Text = ProfileHelper.ToDisplayName(_activeProfile);
            _lblSideMode.ForeColor = pColor;
            int hz = _powerEngine.CachedRefreshRate;
            _lblSideMeta.Text = string.Format("{0}  •  {1}",
                _lastReading.OnAcPower ? "AC Power" : "Battery",
                hz > 0 ? (hz + "Hz") : "--");
            if (_powerEngine.IsFocusPaused)
            {
                _lblSideFocus.Text = "Paused: " + _powerEngine.FocusReason;
                _lblSideFocus.ForeColor = Theme.AccentAmber;
            }
            else if (_powerEngine.IsDimmed)
            {
                _lblSideFocus.Text = "Idle Dim Active";
                _lblSideFocus.ForeColor = Theme.AccentEmeraldSoft;
            }
            else
            {
                _lblSideFocus.Text = "VoltGuard 1.0";
                _lblSideFocus.ForeColor = Theme.TextMuted;
            }

            // Dashboard top badge
            if (_powerEngine.IsFocusPaused)
            {
                _lblDashBadge.Text = "FOCUS GUARD ON";
                _lblDashBadge.ForeColor = Theme.AccentAmber;
                _lblDashBadge.BackColor = Color.FromArgb(48, 38, 18);
            }
            else if (_lastReading.OnAcPower)
            {
                _lblDashBadge.Text = "AC POWER";
                _lblDashBadge.ForeColor = Theme.AccentCyan;
                _lblDashBadge.BackColor = Color.FromArgb(18, 38, 52);
            }
            else
            {
                _lblDashBadge.Text = "ON BATTERY";
                _lblDashBadge.ForeColor = Theme.AccentEmeraldSoft;
                _lblDashBadge.BackColor = Color.FromArgb(18, 44, 36);
            }

            // Gauge
            _gauge.HasBattery = _lastReading.HasBattery;
            _gauge.Percent = _lastReading.Percent;
            _gauge.IsCharging = _lastReading.IsCharging;
            _gauge.OnAcPower = _lastReading.OnAcPower;
            _gauge.CenterSubtext = _lastReading.StatusText;
            if (_lastReading.HasBattery && !_lastReading.OnAcPower && _lastReading.Percent <= 20)
                _gauge.RingColor = Theme.AccentRed;
            else
                _gauge.RingColor = pColor;
            _gauge.Invalidate();

            _lblEtaVal.Text = Theme.FormatMinutes(_lastReading.EstimatedMinutesLeft);
            _lblHealthMiniVal.Text = _lastReading.HealthPercent > 0
                ? string.Format("{0:0}%", _lastReading.HealthPercent)
                : "--";

            // Sparklines
            _dashSpark.LineColor = pColor;
            _dashSpark.SetData(_batteryMonitor.WattHistory, _batteryMonitor.BaselineWatts);
            _healthSpark.LineColor = pColor;
            _healthSpark.SetData(_batteryMonitor.WattHistory, _batteryMonitor.BaselineWatts);

            // Mini stats
            _lblStatHz.Text = hz > 0 ? (hz + "Hz") : "--";
            _lblStatEcoApps.Text = _processGuard.ThrottledCount.ToString();
            _lblStatProtApps.Text = _processGuard.ProtectedCount.ToString();

            // Health KPIs
            if (_lastReading.HealthPercent > 0)
            {
                _lblHHealth.Text = string.Format("{0:0.0}%", _lastReading.HealthPercent);
                _lblHHealthSub.Text = _lastReading.WearPercent > 0.5
                    ? string.Format("{0:0.0}% capacity wear", _lastReading.WearPercent)
                    : "Excellent condition";
            }
            else
            {
                _lblHHealth.Text = _lastReading.HasBattery ? "N/A" : "AC";
                _lblHHealthSub.Text = _lastReading.HasBattery ? "Controller limited" : "No battery";
            }

            if (_lastReading.FullChargeMwh > 0 && _lastReading.DesignCapacityMwh > 0)
            {
                _lblHCap.Text = string.Format("{0:0.0} Wh", _lastReading.FullChargeMwh / 1000.0);
                _lblHCapSub.Text = string.Format("of {0:0.0} Wh design", _lastReading.DesignCapacityMwh / 1000.0);
            }
            else
            {
                _lblHCap.Text = "--";
                _lblHCapSub.Text = _lastReading.Source + " telemetry";
            }

            string cycText = _lastReading.CycleCount > 0 ? _lastReading.CycleCount.ToString() : "--";
            _lblHCycles.Text = cycText;
            _lblHCyclesSub.Text = _lastReading.VoltageMv > 0
                ? string.Format("{0:0.00} V live", _lastReading.VoltageMv / 1000.0)
                : "Cycles unavailable";

            int extraMins = _batteryMonitor.EstimatedExtraMinutesSession;
            _lblHSaved.Text = extraMins > 0 ? ("+" + Theme.FormatMinutes(extraMins)) : "0m";
            _lblHSavedSub.Text = _batteryMonitor.BaselineWatts > 0.5
                ? string.Format("vs {0:0.0}W baseline", _batteryMonitor.BaselineWatts)
                : "Run Normal briefly";

            string modeCmp = _batteryMonitor.GetModeComparisonSummary();
            if (!string.IsNullOrEmpty(modeCmp))
            {
                _lblBaselineNote.Text = modeCmp;
            }
            else if (_batteryMonitor.BaselineWatts > 0.5)
            {
                _lblBaselineNote.Text = string.Format("Normal baseline measured at {0:0.0} W. Current reading: {1:0.0} W ({2}).",
                    _batteryMonitor.BaselineWatts, _lastReading.PowerWatts, _lastReading.Source);
            }
        }

        private void Save()
        {
            SettingsStore.SaveSettings(_settings);
        }

        private void ExitAndRestore()
        {
            _isExiting = true;
            Close();
        }
    }
}
