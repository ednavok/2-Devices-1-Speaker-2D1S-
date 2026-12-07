using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IPadAudioBridge
{
    public sealed class MainForm : Form
    {
        // Dark title bar support for Windows 10/11
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        // Palette
        private static readonly Color BgWindow = Color.FromArgb(18, 20, 28);
        private static readonly Color BgCard = Color.FromArgb(26, 29, 41);
        private static readonly Color BgItemSelected = Color.FromArgb(42, 48, 72);
        private static readonly Color BorderSubtle = Color.FromArgb(46, 51, 70);
        private static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
        private static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
        private static readonly Color AccentPrimary = Color.FromArgb(79, 70, 229);
        private static readonly Color AccentDanger = Color.FromArgb(220, 38, 38);
        private static readonly Color AccentSuccess = Color.FromArgb(22, 163, 74);
        private static readonly Color AccentWarning = Color.FromArgb(217, 119, 6);
        private static readonly Color ButtonSecondary = Color.FromArgb(38, 43, 60);

        private readonly AudioBridgeManager _manager;
        private readonly AppSettings _settings;
        private readonly bool _startMinimized;

        private Label _statusBadge;
        private Label _statusDetailLabel;
        private ListBox _deviceListBox;
        private Label _emptyStateLabel;
        private Button _connectButton;
        private Button _refreshButton;
        private CheckBox _autoReconnectCheck;
        private CheckBox _minimizeToTrayCheck;
        private CheckBox _startWithWindowsCheck;
        private Label _logLabel;

        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _trayStatusItem;
        private ToolStripMenuItem _trayToggleConnectItem;
        private Icon _iconDisconnected;
        private Icon _iconConnecting;
        private Icon _iconConnected;

        private bool _isExiting;
        private bool _autoConnectAttempted;
        private bool _updatingCheckboxes;
        private BridgeState _currentState = BridgeState.Disconnected;

        public MainForm(bool startMinimized)
        {
            _startMinimized = startMinimized;
            _settings = SettingsStore.Load();
            _manager = new AudioBridgeManager();
            _manager.AutoReconnectEnabled = _settings.AutoReconnect;

            _iconDisconnected = IconFactory.CreateAppIcon(BridgeState.Disconnected);
            _iconConnecting = IconFactory.CreateAppIcon(BridgeState.Connecting);
            _iconConnected = IconFactory.CreateAppIcon(BridgeState.Connected);

            InitializeUi();
            InitializeTray();
            WireEvents();
        }

        private void InitializeUi()
        {
            Text = "iPad Audio Bridge";
            Icon = _iconDisconnected;
            BackColor = BgWindow;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 520);
            DoubleBuffered = true;

            // Header
            Label titleLabel = new Label();
            titleLabel.Text = "iPad Audio Bridge";
            titleLabel.Font = new Font("Segoe UI Semibold", 15f, FontStyle.Bold);
            titleLabel.ForeColor = TextPrimary;
            titleLabel.AutoSize = true;
            titleLabel.Location = new Point(22, 18);
            Controls.Add(titleLabel);

            Label subtitleLabel = new Label();
            subtitleLabel.Text = "Hear your iPad & laptop together through your wired earbuds";
            subtitleLabel.Font = new Font("Segoe UI", 8.8f, FontStyle.Regular);
            subtitleLabel.ForeColor = TextSecondary;
            subtitleLabel.AutoSize = true;
            subtitleLabel.Location = new Point(23, 48);
            Controls.Add(subtitleLabel);

            _statusBadge = new Label();
            _statusBadge.Text = "Disconnected";
            _statusBadge.Font = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
            _statusBadge.ForeColor = Color.White;
            _statusBadge.BackColor = ButtonSecondary;
            _statusBadge.TextAlign = ContentAlignment.MiddleCenter;
            _statusBadge.Size = new Size(118, 26);
            _statusBadge.Location = new Point(320, 22);
            Controls.Add(_statusBadge);

            // Devices section header
            Label devicesHeader = new Label();
            devicesHeader.Text = "PAIRED BLUETOOTH AUDIO DEVICES";
            devicesHeader.Font = new Font("Segoe UI Semibold", 8f, FontStyle.Bold);
            devicesHeader.ForeColor = TextSecondary;
            devicesHeader.AutoSize = true;
            devicesHeader.Location = new Point(23, 82);
            Controls.Add(devicesHeader);

            // Device list container card
            Panel listPanel = new Panel();
            listPanel.BackColor = BgCard;
            listPanel.Location = new Point(22, 102);
            listPanel.Size = new Size(416, 152);
            listPanel.Paint += DrawCardBorder;
            Controls.Add(listPanel);

            _deviceListBox = new ListBox();
            _deviceListBox.BackColor = BgCard;
            _deviceListBox.ForeColor = TextPrimary;
            _deviceListBox.BorderStyle = BorderStyle.None;
            _deviceListBox.DrawMode = DrawMode.OwnerDrawFixed;
            _deviceListBox.ItemHeight = 44;
            _deviceListBox.IntegralHeight = false;
            _deviceListBox.Location = new Point(6, 6);
            _deviceListBox.Size = new Size(404, 140);
            _deviceListBox.DrawItem += OnDeviceListDrawItem;
            _deviceListBox.SelectedIndexChanged += OnDeviceSelectionChanged;
            _deviceListBox.DoubleClick += OnDeviceListDoubleClick;
            listPanel.Controls.Add(_deviceListBox);

            _emptyStateLabel = new Label();
            _emptyStateLabel.Text =
                "No paired iPad / phone detected yet.\r\n\r\n" +
                "1. Click 'Bluetooth Settings' below\r\n" +
                "2. Pair your iPad with this laptop\r\n" +
                "3. Click 'Refresh' and then 'Connect Audio'";
            _emptyStateLabel.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            _emptyStateLabel.ForeColor = TextSecondary;
            _emptyStateLabel.BackColor = BgCard;
            _emptyStateLabel.TextAlign = ContentAlignment.MiddleCenter;
            _emptyStateLabel.Location = new Point(16, 14);
            _emptyStateLabel.Size = new Size(384, 124);
            listPanel.Controls.Add(_emptyStateLabel);
            _emptyStateLabel.BringToFront();

            // Primary action buttons
            _connectButton = CreateStyledButton("Connect Audio", AccentPrimary, new Point(22, 266), new Size(306, 40));
            _connectButton.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
            _connectButton.Click += OnConnectButtonClick;
            Controls.Add(_connectButton);

            _refreshButton = CreateStyledButton("Refresh", ButtonSecondary, new Point(338, 266), new Size(100, 40));
            _refreshButton.Click += OnRefreshButtonClick;
            Controls.Add(_refreshButton);

            // Live status detail text
            _statusDetailLabel = new Label();
            _statusDetailLabel.Text = "Select your iPad and click Connect Audio to begin streaming.";
            _statusDetailLabel.Font = new Font("Segoe UI", 8.8f, FontStyle.Regular);
            _statusDetailLabel.ForeColor = TextSecondary;
            _statusDetailLabel.Location = new Point(22, 314);
            _statusDetailLabel.Size = new Size(416, 20);
            _statusDetailLabel.AutoEllipsis = true;
            Controls.Add(_statusDetailLabel);

            // Settings card
            Panel settingsPanel = new Panel();
            settingsPanel.BackColor = BgCard;
            settingsPanel.Location = new Point(22, 342);
            settingsPanel.Size = new Size(416, 98);
            settingsPanel.Paint += DrawCardBorder;
            Controls.Add(settingsPanel);

            _autoReconnectCheck = CreateStyledCheckBox("Auto-reconnect to last iPad / device", new Point(14, 12), _settings.AutoReconnect);
            _autoReconnectCheck.CheckedChanged += OnSettingsCheckChanged;
            settingsPanel.Controls.Add(_autoReconnectCheck);

            _minimizeToTrayCheck = CreateStyledCheckBox("Keep running in system tray when window is closed", new Point(14, 40), _settings.MinimizeToTray);
            _minimizeToTrayCheck.CheckedChanged += OnSettingsCheckChanged;
            settingsPanel.Controls.Add(_minimizeToTrayCheck);

            _startWithWindowsCheck = CreateStyledCheckBox("Start minimized when Windows starts", new Point(14, 68), SettingsStore.IsStartWithWindowsEnabled());
            _startWithWindowsCheck.CheckedChanged += OnStartWithWindowsChanged;
            settingsPanel.Controls.Add(_startWithWindowsCheck);

            // Utility links row
            Button btSettingsBtn = CreateStyledButton("Bluetooth Settings", ButtonSecondary, new Point(22, 452), new Size(202, 34));
            btSettingsBtn.Click += delegate { OpenWindowsUri("ms-settings:bluetooth"); };
            Controls.Add(btSettingsBtn);

            Button mixerBtn = CreateStyledButton("Windows Volume Mixer", ButtonSecondary, new Point(236, 452), new Size(202, 34));
            mixerBtn.Click += delegate { OpenWindowsUri("ms-settings:apps-volume"); };
            Controls.Add(mixerBtn);

            // Bottom subtle activity line
            _logLabel = new Label();
            _logLabel.Text = "Ready.";
            _logLabel.Font = new Font("Segoe UI", 8f, FontStyle.Regular);
            _logLabel.ForeColor = Color.FromArgb(100, 116, 139);
            _logLabel.Location = new Point(22, 495);
            _logLabel.Size = new Size(416, 18);
            _logLabel.AutoEllipsis = true;
            Controls.Add(_logLabel);
        }

        private void InitializeTray()
        {
            ContextMenuStrip trayMenu = new ContextMenuStrip();

            _trayStatusItem = new ToolStripMenuItem("Status: Disconnected");
            _trayStatusItem.Enabled = false;
            trayMenu.Items.Add(_trayStatusItem);

            trayMenu.Items.Add(new ToolStripSeparator());

            _trayToggleConnectItem = new ToolStripMenuItem("Connect to last device");
            _trayToggleConnectItem.Click += OnTrayToggleConnectClick;
            trayMenu.Items.Add(_trayToggleConnectItem);

            ToolStripMenuItem showItem = new ToolStripMenuItem("Open iPad Audio Bridge");
            showItem.Click += delegate { RestoreFromTray(); };
            trayMenu.Items.Add(showItem);

            ToolStripMenuItem mixerItem = new ToolStripMenuItem("Open Volume Mixer");
            mixerItem.Click += delegate { OpenWindowsUri("ms-settings:apps-volume"); };
            trayMenu.Items.Add(mixerItem);

            trayMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { ExitApplication(); };
            trayMenu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = _iconDisconnected;
            _trayIcon.Text = "iPad Audio Bridge - Disconnected";
            _trayIcon.ContextMenuStrip = trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { RestoreFromTray(); };
        }

        private void WireEvents()
        {
            _manager.DevicesChanged += OnManagerDevicesChanged;
            _manager.StateChanged += OnManagerStateChanged;
            _manager.LogMessage += OnManagerLogMessage;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int useDark = 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
            }
            catch
            {
                // Non-critical on older Windows builds.
            }
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (_startMinimized)
            {
                HideToTray(false);
            }

            _manager.StartWatching();
            await _manager.RefreshDevicesAsync();
            TryAutoConnectLastDevice();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_isExiting && _settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray(true);
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.WM_SHOW_EXISTING_INSTANCE)
            {
                RestoreFromTray();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _manager.DevicesChanged -= OnManagerDevicesChanged;
                _manager.StateChanged -= OnManagerStateChanged;
                _manager.LogMessage -= OnManagerLogMessage;
                _manager.Dispose();

                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }

                if (_iconDisconnected != null) _iconDisconnected.Dispose();
                if (_iconConnecting != null) _iconConnecting.Dispose();
                if (_iconConnected != null) _iconConnected.Dispose();
            }
            base.Dispose(disposing);
        }

        private void HideToTray(bool showBalloon)
        {
            Hide();
            ShowInTaskbar = false;
            if (showBalloon && _trayIcon != null)
            {
                string tip = _currentState == BridgeState.Connected
                    ? "Still streaming iPad audio in the background. Double-click the tray icon to reopen."
                    : "Running in the system tray. Double-click the icon to reopen.";
                _trayIcon.ShowBalloonTip(2000, "iPad Audio Bridge", tip, ToolTipIcon.Info);
            }
        }

        public void RestoreFromTray()
        {
            ShowInTaskbar = true;
            Show();
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            BringToFront();
        }

        private void ExitApplication()
        {
            _isExiting = true;
            _manager.Disconnect();
            Close();
        }

        private void OnManagerDevicesChanged(IList<AudioSourceDevice> devices)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<IList<AudioSourceDevice>>(OnManagerDevicesChanged), devices);
                return;
            }

            AudioSourceDevice previouslySelected = _deviceListBox.SelectedItem as AudioSourceDevice;
            string preferredId = previouslySelected != null
                ? previouslySelected.Id
                : (!string.IsNullOrEmpty(_manager.ActiveDeviceId) ? _manager.ActiveDeviceId : _settings.LastDeviceId);

            _deviceListBox.BeginUpdate();
            _deviceListBox.Items.Clear();
            int selectIndex = -1;

            for (int i = 0; i < devices.Count; i++)
            {
                AudioSourceDevice dev = devices[i];
                _deviceListBox.Items.Add(dev);
                if (!string.IsNullOrEmpty(preferredId) && string.Equals(dev.Id, preferredId, StringComparison.OrdinalIgnoreCase))
                {
                    selectIndex = i;
                }
            }

            if (selectIndex < 0 && _deviceListBox.Items.Count > 0)
            {
                selectIndex = 0;
            }

            if (selectIndex >= 0)
            {
                _deviceListBox.SelectedIndex = selectIndex;
            }

            _deviceListBox.EndUpdate();
            _emptyStateLabel.Visible = (_deviceListBox.Items.Count == 0);

            UpdateButtons();
            TryAutoConnectLastDevice();
        }

        private async void TryAutoConnectLastDevice()
        {
            if (_autoConnectAttempted || !_settings.AutoReconnect || string.IsNullOrEmpty(_settings.LastDeviceId))
            {
                return;
            }

            if (_manager.State != BridgeState.Disconnected)
            {
                return;
            }

            IList<AudioSourceDevice> devices = _manager.GetDevicesSnapshot();
            AudioSourceDevice match = devices.FirstOrDefault(
                d => string.Equals(d.Id, _settings.LastDeviceId, StringComparison.OrdinalIgnoreCase));

            if (match != null)
            {
                _autoConnectAttempted = true;
                await _manager.ConnectAsync(match.Id, match.Name, false);
            }
        }

        private void OnManagerStateChanged(BridgeState state, string deviceName, string detail)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<BridgeState, string, string>(OnManagerStateChanged), state, deviceName, detail);
                return;
            }

            _currentState = state;
            _statusDetailLabel.Text = detail;

            switch (state)
            {
                case BridgeState.Connected:
                    _statusBadge.Text = "Streaming Audio";
                    _statusBadge.BackColor = AccentSuccess;
                    Icon = _iconConnected;
                    _trayIcon.Icon = _iconConnected;
                    _trayIcon.Text = TruncateTrayText("iPad Audio Bridge - Connected: " + deviceName);
                    _trayStatusItem.Text = "Streaming: " + deviceName;
                    _trayToggleConnectItem.Text = "Disconnect";
                    _trayToggleConnectItem.Enabled = true;
                    break;

                case BridgeState.Connecting:
                    _statusBadge.Text = "Connecting...";
                    _statusBadge.BackColor = AccentWarning;
                    Icon = _iconConnecting;
                    _trayIcon.Icon = _iconConnecting;
                    _trayIcon.Text = "iPad Audio Bridge - Connecting...";
                    _trayStatusItem.Text = "Connecting to " + deviceName + "...";
                    _trayToggleConnectItem.Text = "Cancel Connection";
                    _trayToggleConnectItem.Enabled = true;
                    break;

                case BridgeState.Reconnecting:
                    _statusBadge.Text = "Reconnecting...";
                    _statusBadge.BackColor = AccentWarning;
                    Icon = _iconConnecting;
                    _trayIcon.Icon = _iconConnecting;
                    _trayIcon.Text = "iPad Audio Bridge - Reconnecting...";
                    _trayStatusItem.Text = "Reconnecting to " + deviceName + "...";
                    _trayToggleConnectItem.Text = "Stop Reconnecting";
                    _trayToggleConnectItem.Enabled = true;
                    break;

                default:
                    _statusBadge.Text = "Disconnected";
                    _statusBadge.BackColor = ButtonSecondary;
                    Icon = _iconDisconnected;
                    _trayIcon.Icon = _iconDisconnected;
                    _trayIcon.Text = "iPad Audio Bridge - Disconnected";
                    _trayStatusItem.Text = "Status: Disconnected";
                    _trayToggleConnectItem.Text = string.IsNullOrEmpty(_settings.LastDeviceName)
                        ? "Connect Audio"
                        : "Connect (" + _settings.LastDeviceName + ")";
                    _trayToggleConnectItem.Enabled = (_deviceListBox.Items.Count > 0 || !string.IsNullOrEmpty(_settings.LastDeviceId));
                    break;
            }

            _deviceListBox.Invalidate();
            UpdateButtons();
        }

        private void OnManagerLogMessage(string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(OnManagerLogMessage), message);
                return;
            }

            _logLabel.Text = string.Format("[{0}] {1}", DateTime.Now.ToString("HH:mm:ss"), message);
        }

        private async void OnConnectButtonClick(object sender, EventArgs e)
        {
            if (_currentState == BridgeState.Connected || _currentState == BridgeState.Reconnecting || _currentState == BridgeState.Connecting)
            {
                _manager.Disconnect();
                return;
            }

            AudioSourceDevice selected = _deviceListBox.SelectedItem as AudioSourceDevice;
            if (selected == null)
            {
                return;
            }

            _settings.LastDeviceId = selected.Id;
            _settings.LastDeviceName = selected.Name;
            SettingsStore.Save(_settings);

            await _manager.ConnectAsync(selected.Id, selected.Name, false);
        }

        private async void OnTrayToggleConnectClick(object sender, EventArgs e)
        {
            if (_currentState != BridgeState.Disconnected)
            {
                _manager.Disconnect();
                return;
            }

            AudioSourceDevice target = _deviceListBox.SelectedItem as AudioSourceDevice;
            if (target != null)
            {
                _settings.LastDeviceId = target.Id;
                _settings.LastDeviceName = target.Name;
                SettingsStore.Save(_settings);
                await _manager.ConnectAsync(target.Id, target.Name, false);
            }
            else if (!string.IsNullOrEmpty(_settings.LastDeviceId))
            {
                await _manager.ConnectAsync(_settings.LastDeviceId, _settings.LastDeviceName, false);
            }
            else
            {
                RestoreFromTray();
            }
        }

        private async void OnRefreshButtonClick(object sender, EventArgs e)
        {
            _refreshButton.Enabled = false;
            try
            {
                await _manager.RefreshDevicesAsync();
            }
            finally
            {
                _refreshButton.Enabled = true;
            }
        }

        private void OnDeviceSelectionChanged(object sender, EventArgs e)
        {
            UpdateButtons();
        }

        private void OnDeviceListDoubleClick(object sender, EventArgs e)
        {
            if (_deviceListBox.SelectedItem != null && _currentState == BridgeState.Disconnected)
            {
                OnConnectButtonClick(sender, e);
            }
        }

        private void OnSettingsCheckChanged(object sender, EventArgs e)
        {
            if (_updatingCheckboxes) return;
            _settings.AutoReconnect = _autoReconnectCheck.Checked;
            _settings.MinimizeToTray = _minimizeToTrayCheck.Checked;
            _manager.AutoReconnectEnabled = _settings.AutoReconnect;
            SettingsStore.Save(_settings);
        }

        private void OnStartWithWindowsChanged(object sender, EventArgs e)
        {
            if (_updatingCheckboxes) return;
            bool desired = _startWithWindowsCheck.Checked;
            bool ok = SettingsStore.SetStartWithWindows(desired, Application.ExecutablePath);
            if (!ok)
            {
                _updatingCheckboxes = true;
                _startWithWindowsCheck.Checked = !desired;
                _updatingCheckboxes = false;
                OnManagerLogMessage("Could not update Windows startup setting.");
            }
            else
            {
                OnManagerLogMessage(desired ? "Enabled start with Windows." : "Disabled start with Windows.");
            }
        }

        private void UpdateButtons()
        {
            if (_currentState == BridgeState.Connected)
            {
                _connectButton.Text = "Disconnect Audio";
                _connectButton.BackColor = AccentDanger;
                _connectButton.Enabled = true;
            }
            else if (_currentState == BridgeState.Connecting)
            {
                _connectButton.Text = "Cancel Connecting";
                _connectButton.BackColor = AccentWarning;
                _connectButton.Enabled = true;
            }
            else if (_currentState == BridgeState.Reconnecting)
            {
                _connectButton.Text = "Stop Auto-Reconnect";
                _connectButton.BackColor = AccentWarning;
                _connectButton.Enabled = true;
            }
            else
            {
                _connectButton.Text = "Connect Audio";
                _connectButton.BackColor = AccentPrimary;
                _connectButton.Enabled = (_deviceListBox.SelectedItem != null);
            }
        }

        private void OnDeviceListDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _deviceListBox.Items.Count)
            {
                return;
            }

            AudioSourceDevice dev = _deviceListBox.Items[e.Index] as AudioSourceDevice;
            if (dev == null) return;

            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool isActive = _currentState == BridgeState.Connected &&
                string.Equals(dev.Id, _manager.ActiveDeviceId, StringComparison.OrdinalIgnoreCase);

            Rectangle rowBounds = e.Bounds;
            using (SolidBrush bg = new SolidBrush(isSelected ? BgItemSelected : BgCard))
            {
                e.Graphics.FillRectangle(bg, rowBounds);
            }

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            // Status dot
            Color dotColor = isActive ? AccentSuccess : Color.FromArgb(100, 116, 139);
            using (SolidBrush dotBrush = new SolidBrush(dotColor))
            {
                e.Graphics.FillEllipse(dotBrush, rowBounds.X + 12, rowBounds.Y + 17, 10, 10);
            }

            // Device name
            using (Font nameFont = new Font("Segoe UI Semibold", 10f, FontStyle.Bold))
            using (SolidBrush nameBrush = new SolidBrush(TextPrimary))
            {
                Rectangle textRect = new Rectangle(rowBounds.X + 32, rowBounds.Y + 6, rowBounds.Width - 120, 20);
                TextRenderer.DrawText(e.Graphics, dev.Name, nameFont, textRect, TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            // Subtitle
            string subText = isActive
                ? "Streaming audio to laptop earbuds"
                : (string.Equals(dev.Id, _settings.LastDeviceId, StringComparison.OrdinalIgnoreCase)
                    ? "Last connected device"
                    : "Paired Bluetooth audio source");

            using (Font subFont = new Font("Segoe UI", 8f, FontStyle.Regular))
            {
                Rectangle subRect = new Rectangle(rowBounds.X + 32, rowBounds.Y + 24, rowBounds.Width - 110, 16);
                TextRenderer.DrawText(e.Graphics, subText, subFont, subRect, isActive ? Color.FromArgb(134, 239, 172) : TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            // Right badge if streaming
            if (isActive)
            {
                using (Font tagFont = new Font("Segoe UI Semibold", 7.5f, FontStyle.Bold))
                {
                    Rectangle tagRect = new Rectangle(rowBounds.Right - 72, rowBounds.Y + 12, 62, 20);
                    using (SolidBrush tagBg = new SolidBrush(AccentSuccess))
                    {
                        e.Graphics.FillRectangle(tagBg, tagRect);
                    }
                    TextRenderer.DrawText(e.Graphics, "LIVE", tagFont, tagRect, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
        }

        private static void DrawCardBorder(object sender, PaintEventArgs e)
        {
            Panel panel = sender as Panel;
            if (panel == null) return;
            using (Pen pen = new Pen(BorderSubtle, 1))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
            }
        }

        private static Button CreateStyledButton(string text, Color backColor, Point location, Size size)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.BackColor = backColor;
            btn.ForeColor = Color.White;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.Cursor = Cursors.Hand;
            btn.Location = location;
            btn.Size = size;
            return btn;
        }

        private static CheckBox CreateStyledCheckBox(string text, Point location, bool isChecked)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.ForeColor = TextPrimary;
            cb.BackColor = BgCard;
            cb.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            cb.AutoSize = true;
            cb.Location = location;
            cb.Checked = isChecked;
            return cb;
        }

        private void OpenWindowsUri(string uri)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                OnManagerLogMessage("Could not open " + uri + ": " + ex.Message);
            }
        }

        private static string TruncateTrayText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "iPad Audio Bridge";
            // NotifyIcon.Text is limited to 63 chars on .NET Framework 4.x
            return text.Length <= 63 ? text : text.Substring(0, 60) + "...";
        }
    }
}
