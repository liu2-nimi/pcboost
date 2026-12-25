using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace PCBoost
{
    internal sealed class MainForm : Form
    {
        private const int LogicalWidth = 560;
        private const int LogicalHeight = 260; // 560 / 260 = 2.154, landscape phone slightly narrower than 20:9
        private const int WmNcLButtonDown = 0xA1;
        private const int HtCaption = 2;
        private const int ContinuousIntervalMs = 1000;

        private readonly float _scale;
        private readonly List<Font> _ownedFonts = new List<Font>();
        private Bitmap _backdropCache;
        private int _backdropCacheWidth;
        private int _backdropCacheHeight;
        private readonly BoostButton _boostButton;
        private readonly ContinuousToggle _continuousToggle;
        private readonly DeepCleanButton _deepCleanButton;
        private readonly SettingsButton _settingsButton;
        private readonly AdminToggle _adminToggle;
        private readonly MiniButton _minButton;
        private readonly MiniButton _closeButton;
        private readonly Label _titleLabel;
        private readonly Label _subtitleLabel;
        private readonly Label _statusLabel;
        private readonly Label _detailLine1;
        private readonly Label _detailLine2;
        private readonly Label _footerLabel;
        private readonly ProgressStrip _progressStrip;
        private readonly System.Windows.Forms.Timer _uiTimer;

        private MemoryInfo _memory = new MemoryInfo();
        private float _progress;
        private float _progressDisplay;
        private int _lastMemoryPoll;
        private bool _running;
        private bool _closing;
        private bool _hasResult;
        private bool _processCloseSkipped;
        private bool _processScanFailed;
        private bool _continuousOn;
        private bool _continuousCycle;
        private int _continuousCount;
        private int _continuousNextAt;
        private int _continuousLastSecond = -1;
        private int _deepCleanStartTick;
        private bool _deepCleanRunning;
        private bool _deepCleanPending;
        private bool _adminActive;
        private bool _switchingAdmin;
        private AppSettings _settings;

        public MainForm()
        {
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                _scale = screen.DpiX / 96f;
            }
            if (_scale < 1f) _scale = 1f;
            if (_scale > 3f) _scale = 3f;

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            Text = "一键加速";
            BackColor = Color.FromArgb(8, 15, 30);
            ClientSize = new Size(S(LogicalWidth), S(LogicalHeight));

            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) Icon = appIcon;
            }
            catch { }

            _memory = BoostEngine.GetMemoryInfo();
            _adminActive = AdminMode.IsElevated();
            _settings = AppSettings.Load();
            ProcessJanitor.SetExcludedNames(_settings.ExcludedProcesses);

            _titleLabel = MakeLabel("一键加速", 13.5f, FontStyle.Bold, Theme.TextPrimary,
                R(64, 10, 150, 28), ContentAlignment.MiddleLeft);
            _subtitleLabel = MakeLabel(_adminActive ? "PC BOOST · 管理员 Plus" : "PC BOOST · 轻量整理",
                7.6f, FontStyle.Regular, Theme.TextSecondary,
                R(64, 36, 190, 16), ContentAlignment.MiddleLeft);

            _minButton = new MiniButton(false);
            _minButton.Bounds = R(494, 20, 24, 24);
            _minButton.TabIndex = 4;
            Controls.Add(_minButton);

            _closeButton = new MiniButton(true);
            _closeButton.Bounds = R(526, 20, 24, 24);
            _closeButton.TabIndex = 5;
            Controls.Add(_closeButton);

            MakeLabel("给电脑减减负", 8.8f, FontStyle.Regular, Theme.TextSecondary,
                R(22, 64, 170, 20), ContentAlignment.MiddleCenter);

            _boostButton = new BoostButton();
            _boostButton.AdminPlus = _adminActive;
            _boostButton.Bounds = R(22, 91, 170, 90);
            _boostButton.TabIndex = 0;
            Controls.Add(_boostButton);

            _continuousToggle = new ContinuousToggle();
            _continuousToggle.AdminPlus = _adminActive;
            _continuousToggle.Bounds = R(366, 18, 118, 28);
            _continuousToggle.TabIndex = 2;
            Controls.Add(_continuousToggle);

            _deepCleanButton = new DeepCleanButton();
            _deepCleanButton.AdminPlus = _adminActive;
            _deepCleanButton.Bounds = R(264, 18, 94, 28);
            _deepCleanButton.TabIndex = 1;
            Controls.Add(_deepCleanButton);

            _settingsButton = new SettingsButton();
            _settingsButton.Bounds = R(214, 18, 44, 28);
            _settingsButton.TabIndex = 6;
            _settingsButton.Click += delegate { OpenSettings(); };
            Controls.Add(_settingsButton);

            _adminToggle = new AdminToggle();
            _adminToggle.Bounds = R(24, 184, 164, 28);
            _adminToggle.TabIndex = 3;
            _adminToggle.Checked = _adminActive;
            Controls.Add(_adminToggle);

            _statusLabel = MakeLabel("准备就绪", 12.5f, FontStyle.Bold, Theme.TextPrimary,
                R(226, 74, 290, 34), ContentAlignment.MiddleLeft);
            _statusLabel.AccessibleRole = AccessibleRole.StatusBar;
            _statusLabel.Text = "准备就绪 · 点一下开始清理";

            _detailLine1 = MakeLabel(String.Empty, 9.2f, FontStyle.Regular, Theme.TextSecondary,
                R(226, 110, 290, 26), ContentAlignment.MiddleLeft);
            _detailLine1.Text = BuildLiveMemoryText(_memory);

            _detailLine2 = MakeLabel("点一下开始 · 关闭后台进程前会先确认", 8.2f, FontStyle.Regular,
                Theme.TextMuted, R(226, 136, 290, 24), ContentAlignment.MiddleLeft);
            _detailLine2.AutoEllipsis = true;

            _footerLabel = MakeLabel(
                "深度清洁：关闭除系统应用外的全部应用（含前台/后台）· 会先列出清单并请你确认\n" +
                "一键加速仅关闭符合条件的空闲进程（默认否）· 临时文件仅清理 24 小时前",
                7.2f, FontStyle.Regular, Theme.TextMuted, R(22, 224, 516, 30), ContentAlignment.MiddleCenter);

            _progressStrip = new ProgressStrip();
            _progressStrip.Bounds = R(226, 186, 290, 4);
            _progressStrip.TabIndex = 6;
            _progressStrip.Value = _progressDisplay;
            Controls.Add(_progressStrip);

            MouseDown += BeginWindowDrag;
            _titleLabel.MouseDown += BeginWindowDrag;
            _subtitleLabel.MouseDown += BeginWindowDrag;
            _boostButton.Click += delegate { BeginBoost(); };
            _continuousToggle.CheckedChanged += delegate { ContinuousModeChanged(); };
            _deepCleanButton.Click += delegate { BeginDeepClean(); };
            _adminToggle.CheckedChanged += delegate { AdminModeChanged(); };
            _minButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            _closeButton.Click += delegate { Close(); };
            AcceptButton = _boostButton;

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 33;
            _uiTimer.Tick += UiTimerTick;

            ApplyWindowRegion();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWindowRegion();
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            ApplyWindowRegion();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _uiTimer.Start();
            _boostButton.Focus();
            UpdateAdminToggleAvailability();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _continuousOn = false;
            _continuousNextAt = 0;
            _closing = true;
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _uiTimer.Stop();
            base.OnFormClosed(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_uiTimer != null) _uiTimer.Dispose();
                if (_backdropCache != null)
                {
                    _backdropCache.Dispose();
                    _backdropCache = null;
                }
                for (int i = 0; i < _ownedFonts.Count; i++) _ownedFonts[i].Dispose();
                _ownedFonts.Clear();
            }
            base.Dispose(disposing);
        }

        private int S(float logicalValue)
        {
            return (int)Math.Round(logicalValue * _scale);
        }

        private Rectangle R(float x, float y, float width, float height)
        {
            return new Rectangle(S(x), S(y), S(width), S(height));
        }

        private Label MakeLabel(string text, float size, FontStyle style, Color color,
            Rectangle bounds, ContentAlignment alignment)
        {
            Label label = new Label();
            Font font = new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
            _ownedFonts.Add(font);
            label.Text = text;
            label.AutoSize = false;
            label.Bounds = bounds;
            label.BackColor = Color.Transparent;
            label.ForeColor = color;
            label.Font = font;
            label.TextAlign = alignment;
            label.UseMnemonic = false;
            label.Margin = Padding.Empty;
            label.Padding = Padding.Empty;
            label.TabStop = false;
            Controls.Add(label);
            return label;
        }

        private void ApplyWindowRegion()
        {
            if (!IsHandleCreated || ClientSize.Width < 2 || ClientSize.Height < 2) return;
            int cornerDiameter = S(44f);
            IntPtr region = Native.CreateRoundRectRgn(0, 0, ClientSize.Width + 1, ClientSize.Height + 1,
                cornerDiameter, cornerDiameter);
            if (region == IntPtr.Zero) return;
            if (Native.SetWindowRgn(Handle, region, true) == 0)
            {
                Native.DeleteObject(region);
            }
        }

        internal void PaintBackdropFor(Control child, Graphics graphics)
        {
            EnsureBackdropCache();
            if (_backdropCache != null &&
                child.Left >= 0 && child.Top >= 0 &&
                child.Right <= _backdropCacheWidth && child.Bottom <= _backdropCacheHeight)
            {
                Rectangle destination = new Rectangle(0, 0, child.Width, child.Height);
                Rectangle source = new Rectangle(child.Left, child.Top, child.Width, child.Height);
                graphics.DrawImage(_backdropCache, destination, source, GraphicsUnit.Pixel);
                return;
            }
            GraphicsState state = graphics.Save();
            try
            {
                graphics.TranslateTransform(-child.Left, -child.Top);
                using (PaintEventArgs args = new PaintEventArgs(graphics, child.ClientRectangle))
                {
                    OnPaintBackground(args);
                }
            }
            finally
            {
                graphics.Restore(state);
            }
        }

        private void BeginWindowDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Native.ReleaseCapture();
            Native.SendMessage(Handle, WmNcLButtonDown, new IntPtr(HtCaption), IntPtr.Zero);
        }

        private static void DrawGlow(Graphics graphics, float centerX, float centerY, float radius, Color color)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(centerX - radius, centerY - radius, radius * 2f, radius * 2f);
                using (PathGradientBrush glow = new PathGradientBrush(path))
                {
                    glow.CenterColor = color;
                    glow.SurroundColors = new Color[] { Color.FromArgb(0, color) };
                    graphics.FillPath(glow, path);
                }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            EnsureBackdropCache();
            if (_backdropCache != null)
            {
                graphics.DrawImageUnscaled(_backdropCache, 0, 0);
            }
            else
            {
                GraphicsState fallbackState = graphics.Save();
                try
                {
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.ScaleTransform(_scale, _scale);
                    DrawStaticBackdrop(graphics);
                }
                finally
                {
                    graphics.Restore(fallbackState);
                }
            }

        }

        private void EnsureBackdropCache()
        {
            int width = ClientSize.Width;
            int height = ClientSize.Height;
            if (width < 2 || height < 2) return;
            if (_backdropCache != null && _backdropCacheWidth == width && _backdropCacheHeight == height) return;
            Bitmap fresh = null;
            try
            {
                fresh = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics canvas = Graphics.FromImage(fresh))
                {
                    canvas.Clear(Color.FromArgb(8, 15, 30));
                    GraphicsState state = canvas.Save();
                    try
                    {
                        canvas.SmoothingMode = SmoothingMode.AntiAlias;
                        canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        canvas.ScaleTransform(_scale, _scale);
                        DrawStaticBackdrop(canvas);
                    }
                    finally
                    {
                        canvas.Restore(state);
                    }
                }
                Bitmap old = _backdropCache;
                _backdropCache = fresh;
                _backdropCacheWidth = width;
                _backdropCacheHeight = height;
                fresh = null;
                if (old != null) old.Dispose();
            }
            catch
            {
                if (fresh != null) fresh.Dispose();
            }
        }

        private void DrawStaticBackdrop(Graphics graphics)
        {
            RectangleF full = new RectangleF(0, 0, LogicalWidth, LogicalHeight);
            using (LinearGradientBrush backdrop = new LinearGradientBrush(full,
                Color.FromArgb(7, 14, 29), Color.FromArgb(13, 27, 48), 62f))
            {
                graphics.FillRectangle(backdrop, full);
            }

            DrawGlow(graphics, 512f, 10f, 280f, Color.FromArgb(42, 34, 211, 238));
            DrawGlow(graphics, 4f, 258f, 250f, Color.FromArgb(34, 59, 130, 246));
            DrawGlow(graphics, 98f, 150f, 160f, Color.FromArgb(28, 20, 184, 166));
            DrawGlow(graphics, 560f, 260f, 210f, Color.FromArgb(22, 56, 189, 248));
            DrawGlow(graphics, 370f, 140f, 210f, Color.FromArgb(16, 34, 211, 238));

            RectangleF logo = new RectangleF(22, 15, 34, 34);
            using (GraphicsPath logoPath = Theme.RoundedRect(logo, 11f))
            using (LinearGradientBrush logoBrush = new LinearGradientBrush(logo,
                Color.FromArgb(94, 234, 212), Color.FromArgb(56, 189, 248), 45f))
            {
                graphics.FillPath(logoBrush, logoPath);
            }
            Theme.DrawBolt(graphics, logo.X + logo.Width / 2f, logo.Y + logo.Height / 2f, 21.5f,
                Color.FromArgb(4, 24, 37));

            RectangleF panel = new RectangleF(204, 60, 334, 152);
            using (GraphicsPath panelPath = Theme.RoundedRect(panel, 20f))
            {
                using (LinearGradientBrush panelBrush = new LinearGradientBrush(panel,
                    Color.FromArgb(26, 255, 255, 255), Color.FromArgb(11, 255, 255, 255), 90f))
                {
                    graphics.FillPath(panelBrush, panelPath);
                }
                using (Pen borderPen = new Pen(Color.FromArgb(32, 165, 205, 235), 1f))
                {
                    graphics.DrawPath(borderPen, panelPath);
                }
            }

            RectangleF track = new RectangleF(226, 186, 290, 4);
            using (GraphicsPath trackPath = Theme.RoundedRect(track, 2f))
            using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
            {
                graphics.FillPath(trackBrush, trackPath);
            }

            using (GraphicsPath outlinePath = Theme.RoundedRect(
                new RectangleF(0.5f, 0.5f, LogicalWidth - 1f, LogicalHeight - 1f), 21.5f))
            using (Pen outlinePen = new Pen(Color.FromArgb(64, 100, 154, 205), 1f))
            {
                graphics.DrawPath(outlinePen, outlinePath);
            }
        }

        private static string BuildLiveMemoryText(MemoryInfo memory)
        {
            if (memory.TotalBytes == 0) return "正在读取内存状态…";
            return "内存占用 " + memory.UsedPercent + "% · 可用 " +
                Theme.FormatBytes((long)memory.AvailableBytes);
        }

        private void SetStatus(string text, Color color)
        {
            _statusLabel.Text = text;
            _statusLabel.ForeColor = color;
        }

        private void RefreshMemory()
        {
            MemoryInfo current = BoostEngine.GetMemoryInfo();
            if (current.TotalBytes == 0) return;
            _memory = current;
            if (!_running && !_hasResult)
            {
                string text = BuildLiveMemoryText(current);
                if (_detailLine1.Text != text) _detailLine1.Text = text;
                _detailLine1.ForeColor = Theme.TextSecondary;
            }
        }

        private void UiTimerTick(object sender, EventArgs e)
        {
            int now = Environment.TickCount;
            if (_lastMemoryPoll == 0 || unchecked(now - _lastMemoryPoll) >= 2000)
            {
                _lastMemoryPoll = now;
                RefreshMemory();
            }

            if (_continuousOn && !_closing && !_running)
            {
                if (_continuousNextAt == 0)
                {
                    StartContinuousRun();
                }
                else
                {
                    int remainingMs = unchecked(_continuousNextAt - now);
                    if (remainingMs <= 0)
                    {
                        _continuousNextAt = 0;
                        StartContinuousRun();
                    }
                    else
                    {
                        int remainingSeconds = (int)Math.Ceiling(remainingMs / 1000.0);
                        if (remainingSeconds != _continuousLastSecond)
                        {
                            _continuousLastSecond = remainingSeconds;
                            SetStatus("持续优化中 · 下次 " + remainingSeconds + " 秒后", Theme.Accent);
                        }
                    }
                }
            }

            float progressDifference = _progress - _progressDisplay;
            bool canAnimate = Visible && WindowState != FormWindowState.Minimized;
            if (canAnimate && Math.Abs(progressDifference) > 0.001f)
            {
                _progressDisplay += progressDifference * 0.2f;
                if (Math.Abs(_progress - _progressDisplay) < 0.004f) _progressDisplay = _progress;
            }
            else if (!canAnimate)
            {
                _progressDisplay = _progress;
            }
            _progressStrip.Value = _progressDisplay;

            if (canAnimate) _boostButton.AdvanceAnimation();
        }

        private void ContinuousModeChanged()
        {
            if (_closing) return;
            if (_deepCleanRunning)
            {
                _continuousToggle.Checked = _continuousOn;
                return;
            }
            bool desired = _continuousToggle.Checked;
            if (_continuousOn == desired) return;
            _continuousOn = desired;
            if (_continuousOn)
            {
                _continuousCount = 0;
                _continuousNextAt = 0;
                _continuousLastSecond = -1;
                if (!_running) StartContinuousRun();
            }
            else
            {
                _continuousCycle = false;
                _continuousNextAt = 0;
                _continuousLastSecond = -1;
                if (!_running)
                {
                    if (_hasResult) SetStatus(_adminActive ? "已暂停持续优化 Plus · 可手动加速" : "已暂停持续优化 · 可手动加速", Theme.TextSecondary);
                    else SetStatus("准备就绪 · 点一下开始清理", Theme.TextPrimary);
                }
            }
            UpdateAdminToggleAvailability();
        }

        private void UpdateAdminToggleAvailability()
        {
            if (_adminToggle == null) return;
            bool available = !_closing && !_switchingAdmin && !_running && !_deepCleanRunning && !_continuousOn;
            if (_adminToggle.Enabled != available) _adminToggle.Enabled = available;
        }

        private void AdminModeChanged()
        {
            if (_closing || _switchingAdmin) return;
            bool desired = _adminToggle.Checked;
            if (desired == _adminActive) return;
            if (_running || _deepCleanRunning || _continuousOn)
            {
                _switchingAdmin = true;
                _adminToggle.Checked = _adminActive;
                _switchingAdmin = false;
                return;
            }
            _switchingAdmin = true;
            _adminToggle.Enabled = false;
            _boostButton.Enabled = false;
            _deepCleanButton.Enabled = false;
            _continuousToggle.Enabled = false;
            SetStatus(desired ? "正在请求管理员授权…" : "正在切换回普通模式…", Theme.Accent);
            Invalidate();
            Hide();

            bool toAdmin = desired;
            Thread worker = new Thread(delegate()
            {
                int errorCode;
                bool ok = toAdmin
                    ? AdminMode.TryRestartAsAdministrator(Application.ExecutablePath, out errorCode)
                    : AdminMode.TryRestartNormal(Application.ExecutablePath, out errorCode);
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action<bool, int>(delegate(bool success, int code)
                    {
                        HandleAdminRestartResult(toAdmin, success, code);
                    }));
                }
                catch { }
            });
            worker.IsBackground = true;
            worker.Name = "AdminModeSwitch";
            worker.Start();
        }

        private void HandleAdminRestartResult(bool toAdmin, bool success, int errorCode)
        {
            if (_closing) return;
            _switchingAdmin = true;
            try
            {
                if (success)
                {
                    _closing = true;
                    _continuousOn = false;
                    _uiTimer.Stop();
                    Close();
                    return;
                }
                _adminToggle.Checked = _adminActive;
                _boostButton.Enabled = true;
                _deepCleanButton.Enabled = true;
                _continuousToggle.Enabled = true;
                _adminToggle.Enabled = true;
                string message = errorCode == 1223
                    ? (toAdmin ? "已取消管理员授权 · 保持普通模式" : "已取消退出管理员模式")
                    : (toAdmin ? "无法开启管理员模式 · 错误 " + errorCode : "无法退出管理员模式 · 错误 " + errorCode);
                SetStatus(message, errorCode == 1223 ? Theme.Accent : Theme.Warning);
            }
            finally
            {
                _switchingAdmin = false;
            }
            UpdateAdminToggleAvailability();
            Show();
            Activate();
            Invalidate();
        }

        private void OpenSettings()
        {
            if (_closing || _switchingAdmin) return;
            using (SettingsForm dialog = new SettingsForm(_settings))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result != null)
                {
                    _settings = dialog.Result;
                    try
                    {
                        _settings.Save();
                    }
                    catch
                    {
                        SetStatus("设置未能保存到磁盘", Theme.Warning);
                        return;
                    }
                    ProcessJanitor.SetExcludedNames(_settings.ExcludedProcesses);
                    SetStatus("设置已保存 · 排除 " + _settings.ExcludedProcesses.Count + " 个进程", Theme.Accent);
                    _boostButton.Focus();
                }
            }
        }

        private void StartContinuousRun()
        {
            if (_closing || IsDisposed || _running || !_continuousOn) return;
            _running = true;
            _hasResult = false;
            _continuousCycle = true;
            _continuousCount++;
            bool adminRound = _adminActive &&
                (_continuousCount == 1 || ((_continuousCount - 1) % 30 == 0));
            _processCloseSkipped = false;
            _processScanFailed = false;
            _progress = 0.04f;
            _progressDisplay = 0f;
            _boostButton.Busy = true;
            _boostButton.Enabled = false;
            _detailLine1.Text = BuildLiveMemoryText(_memory);
            _detailLine1.ForeColor = Theme.TextSecondary;
            _detailLine2.ForeColor = Theme.TextMuted;
            _detailLine2.Text = "第 " + _continuousCount + " 轮 · " +
                (adminRound ? "Plus 深度清理，不关闭进程" : "仅安全整理，不关闭进程");
            _detailLine2.AccessibleDescription = "持续优化进行中，不关闭进程";
            SetStatus(_adminActive ? "持续优化 Plus 中 · 正在整理…" : "持续优化中 · 正在整理…", Theme.Accent);
            UpdateAdminToggleAvailability();
            Invalidate();

            Thread worker = new Thread(delegate() { RunBoostOnWorker(null, adminRound, adminRound); });
            worker.IsBackground = true;
            worker.Name = "PCBoost.Continuous";
            worker.Start();
        }

        private void BeginBoost()
        {
            if (_running || _closing) return;
            _running = true;
            _hasResult = false;
            _continuousCycle = false;
            _continuousNextAt = 0;
            _continuousLastSecond = -1;
            _processCloseSkipped = false;
            _processScanFailed = false;
            _progress = 0.04f;
            _progressDisplay = 0f;
            _boostButton.Busy = true;
            _boostButton.Enabled = false;
            UpdateAdminToggleAvailability();
            _detailLine1.Text = BuildLiveMemoryText(_memory);
            _detailLine1.ForeColor = Theme.TextSecondary;
            _detailLine2.ForeColor = Theme.TextMuted;
            _detailLine2.Text = "请稍候 · 找到后会先列出并请你确认";
            _detailLine2.AccessibleDescription = String.Empty;
            SetStatus("正在检查空闲后台进程…", Theme.TextSecondary);
            Invalidate();

            Thread scanner = new Thread(ScanIdleProcessesOnWorker);
            scanner.IsBackground = true;
            scanner.Name = "PCBoost.IdleScan";
            scanner.Start();
        }

        private void ScanIdleProcessesOnWorker()
        {
            List<IdleProcessInfo> candidates = null;
            Exception error = null;
            try
            {
                candidates = ProcessJanitor.FindCandidates();
            }
            catch (Exception exception)
            {
                error = exception;
            }

            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action<List<IdleProcessInfo>, Exception>(AfterIdleScan),
                        new object[] { candidates, error });
                }
            }
            catch (InvalidOperationException) { }
        }

        private void AfterIdleScan(List<IdleProcessInfo> candidates, Exception error)
        {
            if (_closing || IsDisposed) return;
            if (error != null)
            {
                _processScanFailed = true;
                StartBoostWork(null);
                return;
            }
            if (candidates == null || candidates.Count == 0)
            {
                StartBoostWork(null);
                return;
            }

            bool closeThem = false;
            try
            {
                DialogResult answer = MessageBox.Show(this, BuildProcessPrompt(candidates),
                    "确认关闭空闲后台进程", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (_closing || IsDisposed) return;
                closeThem = answer == DialogResult.Yes;
            }
            catch (Exception)
            {
                closeThem = false;
            }

            if (!closeThem) _processCloseSkipped = true;
            StartBoostWork(closeThem ? candidates : null);
        }

        private static string BuildProcessPrompt(List<IdleProcessInfo> candidates)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("发现 " + candidates.Count + " 个长时间静默的后台进程：");
            text.AppendLine();
            for (int i = 0; i < candidates.Count; i++)
            {
                IdleProcessInfo candidate = candidates[i];
                text.AppendLine("  " + candidate.Name + "  (PID " + candidate.Pid + ")  ·  " +
                    Theme.FormatBytes(candidate.WorkingSetBytes));
            }
            text.AppendLine();
            text.AppendLine("判定标准：同账户、无可见窗口、已运行 ≥30 分钟、占用 ≥32 MB，且观察 1.2 秒无 CPU 活动。");
            text.AppendLine("关闭会丢失这些后台程序未保存的状态，且无法撤销。");
            text.AppendLine();
            text.Append("“是”：关闭以上进程并继续加速；“否”：跳过关闭，只做内存整理等安全清理。");
            return text.ToString();
        }

        private void BeginDeepClean()
        {
            if (_closing || IsDisposed || _deepCleanRunning) return;
            if (_running)
            {
                _deepCleanPending = true;
                _detailLine2.ForeColor = Theme.Warning;
                _detailLine2.Text = "已排队 · 本轮结束后开始深度清洁";
                _detailLine2.AccessibleDescription = _detailLine2.Text;
                SetStatus("本轮完成后自动开始深度清洁…", Theme.Warning);
                return;
            }
            _deepCleanPending = false;
            StartDeepCleanNow();
        }

        private void StartDeepCleanNow()
        {
            if (_running || _closing || IsDisposed || _deepCleanRunning) return;
            _running = true;
            _deepCleanRunning = true;
            _hasResult = false;
            _continuousCycle = false;
            _continuousNextAt = 0;
            _continuousLastSecond = -1;
            _deepCleanStartTick = Environment.TickCount;
            _progress = 0.04f;
            _progressDisplay = 0f;
            _boostButton.Busy = false;
            _boostButton.Enabled = false;
            _continuousToggle.Enabled = false;
            _deepCleanButton.Enabled = false;
            _adminToggle.Enabled = false;
            _detailLine1.Text = BuildLiveMemoryText(_memory);
            _detailLine1.ForeColor = Theme.TextSecondary;
            _detailLine2.ForeColor = Theme.TextMuted;
            _detailLine2.Text = _adminActive
                ? "Plus：全账户非系统应用 · 系统进程不会动"
                : "关闭所有非系统应用（含前台窗口）· 系统进程不会动";
            _detailLine2.AccessibleDescription = _adminActive
                ? "Plus 管理员模式：正在扫描所有交互会话的非系统应用，找到后会列出并请你确认"
                : "正在扫描所有非系统应用，找到后会列出并请你确认";
            SetStatus(_adminActive ? "正在检查后台应用（Plus）…" : "正在检查后台应用…", Theme.Warning);
            Invalidate();

            Thread scanner = new Thread(ScanDeepCleanOnWorker);
            scanner.IsBackground = true;
            scanner.Name = "PCBoost.DeepCleanScan";
            scanner.Start();
        }

        private void ScanDeepCleanOnWorker()
        {
            List<IdleProcessInfo> candidates = null;
            Exception error = null;
            try
            {
                candidates = ProcessJanitor.FindDeepCleanCandidates(_adminActive);
            }
            catch (Exception exception)
            {
                error = exception;
            }

            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action<List<IdleProcessInfo>, Exception>(AfterDeepCleanScan),
                        new object[] { candidates, error });
                }
            }
            catch (InvalidOperationException) { }
        }

        private void AfterDeepCleanScan(List<IdleProcessInfo> candidates, Exception error)
        {
            if (_closing || IsDisposed) return;
            if (error != null)
            {
                AbortDeepClean(error);
                return;
            }
            if (candidates == null || candidates.Count == 0)
            {
                FinishDeepCleanNoCandidates();
                return;
            }

            bool closeThem = false;
            try
            {
                DialogResult answer = MessageBox.Show(this, BuildDeepCleanPrompt(candidates, _adminActive),
                    _adminActive ? "确认深度清洁 Plus" : "确认深度清洁", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (_closing || IsDisposed) return;
                closeThem = answer == DialogResult.Yes;
            }
            catch (Exception)
            {
                closeThem = false;
            }

            if (!closeThem)
            {
                EndDeepCleanUi();
                _progress = 0f;
                _progressDisplay = 0f;
                Invalidate();
                _hasResult = false;
                _detailLine1.Text = BuildLiveMemoryText(_memory);
                _detailLine1.ForeColor = Theme.TextSecondary;
                _detailLine2.ForeColor = Theme.TextMuted;
                _detailLine2.Text = "未关闭任何应用 · 可重新点击深度清洁或手动加速";
                _detailLine2.AccessibleDescription = String.Empty;
                SetStatus("已取消 · 没有关闭任何应用", Theme.TextSecondary);
                ResumeContinuousAfterDeepClean();
                _deepCleanButton.Focus();
                return;
            }

            SetStatus("正在关闭 " + candidates.Count + " 个后台应用…", Theme.Warning);
            _detailLine2.Text = "已确认 " + candidates.Count + " 个 · 正在逐一复核并关闭";
            _detailLine2.AccessibleDescription = "正在按确认清单关闭后台应用";
            _progress = 0.55f;
            Invalidate();
            Thread worker = new Thread(delegate() { RunDeepCleanOnWorker(candidates, _adminActive); });
            worker.IsBackground = true;
            worker.Name = "PCBoost.DeepClean";
            worker.Start();
        }

        private void RunDeepCleanOnWorker(List<IdleProcessInfo> candidates, bool adminPlus)
        {
            ProcessCleanupResult result = null;
            Exception error = null;
            try
            {
                result = ProcessJanitor.CloseDeepCleanCandidates(candidates, adminPlus);
            }
            catch (Exception exception)
            {
                error = exception;
            }

            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action<ProcessCleanupResult, Exception>(FinishDeepClean),
                        new object[] { result, error });
                }
            }
            catch (InvalidOperationException) { }
        }

        private void EndDeepCleanUi()
        {
            _deepCleanRunning = false;
            _running = false;
            _boostButton.Busy = false;
            _boostButton.Enabled = true;
            _continuousToggle.Enabled = true;
            _deepCleanButton.Enabled = true;
            UpdateAdminToggleAvailability();
        }

        private void FinishDeepCleanNoCandidates()
        {
            if (_closing || IsDisposed) return;
            EndDeepCleanUi();
            _hasResult = true;
            _progress = 1f;
            _lastMemoryPoll = Environment.TickCount;
            _memory = BoostEngine.GetMemoryInfo();
            _detailLine1.ForeColor = Theme.TextSecondary;
            _detailLine1.Text = BuildLiveMemoryText(_memory);
            _detailLine2.ForeColor = Theme.TextMuted;
            _detailLine2.Text = _adminActive
                ? "Plus 已扫描全账户 · 没有找到可关闭的非系统应用"
                : "没有找到可关闭的非系统应用 · 系统进程未动";
            _detailLine2.AccessibleDescription = String.Empty;
            SetStatus((_adminActive ? "深度清洁 Plus" : "深度清洁") + "完成 · 无需关闭", Theme.Accent);
            ResumeContinuousAfterDeepClean();
            _deepCleanButton.Focus();
        }

        private void AbortDeepClean(Exception error)
        {
            if (_closing || IsDisposed) return;
            _hasResult = false;
            _progress = 0f;
            _progressDisplay = 0f;
            Invalidate();
            _detailLine1.Text = BuildLiveMemoryText(_memory);
            _detailLine1.ForeColor = Theme.TextSecondary;
            _detailLine2.ForeColor = Theme.Danger;
            _detailLine2.Text = "深度清洁检查失败 · " + (error != null ? error.Message : "未知错误");
            _detailLine2.AccessibleDescription = _detailLine2.Text;
            SetStatus("深度清洁检查失败，请重试", Theme.Danger);
            try
            {
                MessageBox.Show(this,
                    "未能检查后台应用：\n" + (error != null ? error.Message : "未知错误"),
                    "一键加速", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception) { }
            EndDeepCleanUi();
            ResumeContinuousAfterDeepClean();
            _deepCleanButton.Focus();
        }

        private void FinishDeepClean(ProcessCleanupResult result, Exception error)
        {
            if (_closing || IsDisposed) return;
            if (error != null || result == null)
            {
                _hasResult = false;
                _progress = 0f;
                _progressDisplay = 0f;
                Invalidate();
                _detailLine1.Text = BuildLiveMemoryText(_memory);
                _detailLine1.ForeColor = Theme.TextSecondary;
                _detailLine2.ForeColor = Theme.Danger;
                _detailLine2.Text = "深度清洁未完成 · " + (error != null ? error.Message : "未知错误");
                _detailLine2.AccessibleDescription = _detailLine2.Text;
                SetStatus("深度清洁失败，请重试", Theme.Danger);
                _deepCleanButton.Focus();
                try
                {
                    MessageBox.Show(this,
                        "未能完成深度清洁：\n" + (error != null ? error.Message : "未知错误"),
                        "一键加速", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch (Exception) { }
                EndDeepCleanUi();
                ResumeContinuousAfterDeepClean();
                _deepCleanButton.Focus();
                return;
            }

            EndDeepCleanUi();
            _hasResult = true;
            _progress = 1f;
            _lastMemoryPoll = Environment.TickCount;
            _memory = BoostEngine.GetMemoryInfo();
            _detailLine1.ForeColor = Theme.TextPrimary;
            _detailLine1.Text = "已关闭 " + result.ClosedCount + " 个应用 · 释放 " +
                Theme.FormatBytes(result.WorkingSetBytesClosed);
            _detailLine2.ForeColor = result.FailedCount == 0 ? Theme.TextMuted : Theme.Warning;
            _detailLine2.Text = result.FailedCount == 0
                ? (_adminActive ? "Plus 已扫描全账户 · 系统进程未动" : "系统进程未动 · 非系统应用已清理")
                : "另有 " + result.FailedCount + " 个未能关闭 · 可重新深度清洁";
            _detailLine2.AccessibleDescription = BuildDeepCleanResultAccessibility(result);
            string seconds = (Math.Max(0, unchecked(Environment.TickCount - _deepCleanStartTick)) / 1000.0)
                .ToString("0.0", CultureInfo.InvariantCulture);
            SetStatus((_adminActive ? "深度清洁 Plus" : "深度清洁") + "完成 · 用时 " + seconds + " 秒", Theme.Accent);
            ResumeContinuousAfterDeepClean();
            _deepCleanButton.Focus();
        }

        private void QueuePendingDeepClean()
        {
            if (!_deepCleanPending || _closing || IsDisposed) return;
            try { BeginInvoke(new Action(StartPendingDeepClean)); }
            catch (InvalidOperationException) { }
        }

        private void StartPendingDeepClean()
        {
            if (_closing || IsDisposed || !_deepCleanPending || _running) return;
            _deepCleanPending = false;
            StartDeepCleanNow();
        }

        private void ResumeContinuousAfterDeepClean()
        {
            if (!_continuousOn) return;
            _continuousCycle = false;
            _continuousNextAt = unchecked(Environment.TickCount + ContinuousIntervalMs);
            _continuousLastSecond = -1;
        }

        private static string BuildDeepCleanPrompt(List<IdleProcessInfo> candidates, bool adminPlus)
        {
            long total = 0;
            List<string> order = new List<string>();
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, long> bytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < candidates.Count; i++)
            {
                IdleProcessInfo candidate = candidates[i];
                total += candidate.WorkingSetBytes;
                string name = String.IsNullOrEmpty(candidate.Name) ? "PID " + candidate.Pid : candidate.Name;
                if (!counts.ContainsKey(name))
                {
                    order.Add(name);
                    counts[name] = 0;
                    bytes[name] = 0;
                }
                counts[name]++;
                bytes[name] += candidate.WorkingSetBytes;
            }

            StringBuilder text = new StringBuilder();
            text.AppendLine(adminPlus
                ? "深度清洁 Plus（管理员模式）将关闭以下所有非系统应用（所有交互账户）："
                : "深度清洁将关闭以下所有非系统应用（当前账户）：");
            text.AppendLine();
            for (int i = 0; i < order.Count; i++)
            {
                string name = order[i];
                text.AppendLine("  " + name + "  ×" + counts[name] + "  ·  " + Theme.FormatBytes(bytes[name]));
            }
            text.AppendLine();
            text.AppendLine("共 " + candidates.Count + " 个进程，约 " + Theme.FormatBytes(total) + "。");
            text.AppendLine(adminPlus
                ? "系统进程、会话 0 服务、受保护进程和应用不会关闭；其他登录账户的应用也在清单内。"
                : "系统进程、受保护进程和应用、其他账户的进程不会关闭；关闭清单包含当前账户的前台和后台非系统应用。");
            text.AppendLine("这会直接结束进程，未保存的工作会丢失且无法撤销；部分应用可能自动重启。");
            text.AppendLine();
            text.Append("“是”：立即关闭以上全部进程；“否”：取消，不关闭任何进程。");
            return text.ToString();
        }

        private static string BuildDeepCleanResultAccessibility(ProcessCleanupResult result)
        {
            if (result == null) return "未关闭任何应用";
            StringBuilder text = new StringBuilder();
            if (result.ClosedNames.Count > 0)
            {
                text.Append("已关闭 " + result.ClosedNames.Count + " 个：");
                text.Append(String.Join("、", result.ClosedNames.ToArray()));
            }
            if (result.FailedNames.Count > 0)
            {
                if (text.Length > 0) text.Append("；");
                text.Append("未能关闭 " + result.FailedNames.Count + " 个：");
                text.Append(String.Join("、", result.FailedNames.ToArray()));
            }
            return text.Length == 0 ? "未关闭任何应用" : text.ToString();
        }

        private void StartBoostWork(List<IdleProcessInfo> toClose)
        {
            if (_closing || IsDisposed) return;
            if (toClose != null && toClose.Count > 0)
            {
                SetStatus("正在关闭 " + toClose.Count + " 个空闲进程…", Theme.TextSecondary);
                _detailLine2.Text = "请稍候 · 只关闭本轮确认的后台进程";
            }
            else if (_processCloseSkipped)
            {
                _detailLine2.Text = "已跳过关闭空闲进程 · 继续安全清理";
                SetStatus("正在整理内存…", Theme.TextSecondary);
            }
            else if (_processScanFailed)
            {
                _detailLine2.Text = "空闲进程检查失败 · 继续安全清理";
                SetStatus("正在整理内存…", Theme.TextSecondary);
            }
            else
            {
                _detailLine2.Text = "未发现符合条件的空闲进程 · 继续清理";
                SetStatus("正在整理内存…", Theme.TextSecondary);
            }

            Thread worker = new Thread(delegate() { RunBoostOnWorker(toClose, _adminActive, _adminActive); });
            worker.IsBackground = true;
            worker.Name = "PCBoost.Worker";
            worker.Start();
        }

        private void RunBoostOnWorker(List<IdleProcessInfo> toClose, bool adminPlus, bool adminCachePurge)
        {
            BoostResult result = null;
            ProcessCleanupResult processResult = null;
            Exception error = null;
            try
            {
                if (toClose != null && toClose.Count > 0)
                {
                    QueueProgress(0, "正在关闭 " + toClose.Count + " 个空闲进程…");
                    processResult = ProcessJanitor.CloseCandidates(toClose);
                }
                result = BoostEngine.Run(null, new Action<int, string>(QueueProgress), adminPlus, adminCachePurge);
            }
            catch (Exception exception)
            {
                error = exception;
            }

            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action<BoostResult, ProcessCleanupResult, Exception>(FinishBoost),
                        new object[] { result, processResult, error });
                }
            }
            catch (InvalidOperationException) { }
        }

        private void QueueProgress(int step, string message)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action<int, string>(ApplyProgress), new object[] { step, message });
                }
            }
            catch (InvalidOperationException) { }
        }

        private void ApplyProgress(int step, string message)
        {
            if (!_running || _closing) return;
            if (step == 0) _progress = 0.08f;
            else if (step == 1) _progress = 0.28f;
            else if (step == 2) _progress = 0.60f;
            else if (step == 3) _progress = 0.86f;
            else if (step == 4) _progress = 0.78f;
            string display;
            if (_continuousOn && _continuousCycle)
            {
                display = (_adminActive ? "持续优化 Plus · " : "持续优化 · ") + message;
            }
            else
            {
                display = (_adminActive ? "Plus · " : String.Empty) + message;
            }
            SetStatus(display, Theme.TextSecondary);
        }

        private void FinishBoost(BoostResult result, ProcessCleanupResult processResult, Exception error)
        {
            if (_closing || IsDisposed) return;
            _running = false;
            _boostButton.Busy = false;
            _boostButton.Enabled = true;
            UpdateAdminToggleAvailability();

            if (error != null || result == null)
            {
                _progress = 0f;
            _progressDisplay = 0f;
                Invalidate();
                if (_continuousOn)
                {
                    _continuousNextAt = unchecked(Environment.TickCount + ContinuousIntervalMs);
                    _continuousLastSecond = -1;
                    SetStatus(_adminActive ? "持续优化 Plus 中 · 本轮失败，稍后重试" : "持续优化中 · 本轮失败，稍后重试", Theme.Danger);
                    _detailLine2.ForeColor = Theme.Danger;
                    _detailLine2.Text = "本轮整理失败 · " + (error != null ? error.Message : "未知错误");
                    _detailLine2.AccessibleDescription = _detailLine2.Text;
                    QueuePendingDeepClean();
                    return;
                }
                SetStatus(_adminActive ? "Plus 加速中断，请重试" : "加速中断，请重试", Theme.Danger);
                _detailLine2.Text = "请关闭提示后重新点击加速";
                _boostButton.Focus();
                MessageBox.Show(this,
                    "未能完成加速：\n" + (error != null ? error.Message : "未知错误"),
                    "一键加速", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                QueuePendingDeepClean();
                return;
            }

            _hasResult = true;
            _progress = 1f;
            _lastMemoryPoll = Environment.TickCount;
            _memory = result.After;

            bool adminCleanAttempted = _adminActive && result.AdminClean != null && result.AdminClean.Attempted;
            bool adminCleanSucceeded = adminCleanAttempted && result.AdminClean.OperationsSucceeded > 0;
            long reportedFreed = result.Trim.BytesTrimmed +
                (adminCleanSucceeded ? result.AdminClean.BytesReleased : 0);
            _detailLine1.ForeColor = Theme.TextPrimary;
            _detailLine1.Text = "内存 " + result.Before.UsedPercent + "% → " + result.After.UsedPercent +
                "% · " + (adminCleanSucceeded ? "Plus 释放 " : "整理 ") + Theme.FormatBytes(reportedFreed);

            string processText;
            if (_processScanFailed) processText = "进程检查失败";
            else if (_processCloseSkipped) processText = "已跳过关闭进程";
            else if (processResult != null && processResult.ClosedCount + processResult.FailedCount > 0)
            {
                int totalAttempts = processResult.ClosedCount + processResult.FailedCount;
                processText = processResult.FailedCount == 0
                    ? "关闭 " + processResult.ClosedCount + " 个空闲进程"
                    : "关闭 " + processResult.ClosedCount + "/" + totalAttempts + " 个空闲进程";
            }
            else processText = "未关闭进程";

            string plusPrefix = String.Empty;
            string plusAccess = String.Empty;
            if (adminCleanAttempted)
            {
                plusPrefix = "Plus " + result.AdminClean.OperationsSucceeded + "/" +
                    result.AdminClean.OperationsAttempted + " 项 · ";
                plusAccess = "；Plus 深度内存清理完成 " + result.AdminClean.OperationsSucceeded + "/" +
                    result.AdminClean.OperationsAttempted + " 项";
                if (!String.IsNullOrEmpty(result.AdminClean.Error))
                {
                    plusAccess += "（" + result.AdminClean.Error + "）";
                }
            }
            string tempAndDns = "临时文件清理 " + Theme.FormatBytes(result.Temp.BytesCleaned) +
                "；DNS 缓存" + (result.DnsFlushed ? "已刷新" : "未刷新");
            _detailLine2.ForeColor = (result.DnsFlushed && !adminCleanAttempted) || (adminCleanSucceeded && result.DnsFlushed)
                ? Theme.TextMuted : Theme.Warning;
            _detailLine2.Text = plusPrefix + processText + " · 临时文件 " + Theme.FormatBytes(result.Temp.BytesCleaned) +
                " · DNS " + (result.DnsFlushed ? "已刷新" : "未刷新");
            _detailLine2.AccessibleDescription = plusPrefix + BuildProcessResultAccessibility(processResult) +
                "；" + tempAndDns + plusAccess;

            string seconds = result.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            if (_continuousOn)
            {
                _continuousNextAt = unchecked(Environment.TickCount + ContinuousIntervalMs);
                _continuousLastSecond = -1;
                SetStatus((_adminActive ? "持续优化 Plus 中 · 下次 " : "持续优化中 · 下次 ") +
                    (ContinuousIntervalMs / 1000) + " 秒后", Theme.Accent);
            }
            else
            {
                _continuousCycle = false;
                SetStatus((_adminActive ? "Plus 加速完成 · 用时 " : "加速完成 · 用时 ") + seconds + " 秒", Theme.Accent);
                _boostButton.Focus();
            }
            QueuePendingDeepClean();
        }

        private static string BuildProcessResultAccessibility(ProcessCleanupResult processResult)
        {
            if (processResult == null) return "未关闭进程";
            StringBuilder text = new StringBuilder();
            if (processResult.ClosedNames.Count > 0)
            {
                text.Append("已关闭：");
                text.Append(String.Join("、", processResult.ClosedNames.ToArray()));
            }
            if (processResult.FailedNames.Count > 0)
            {
                if (text.Length > 0) text.Append("；");
                text.Append("未能关闭：");
                text.Append(String.Join("、", processResult.FailedNames.ToArray()));
            }
            return text.Length == 0 ? "未关闭进程" : text.ToString();
        }
    }
}
