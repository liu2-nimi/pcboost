using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace PCBoost
{
    /// <summary>
    /// Background guard: tray icon, global hotkey Ctrl+Alt+B, and automatic safe
    /// boosts when memory stays above the configured threshold.  It never closes
    /// processes; the confirmation-based process cleanup remains a GUI-only action.
    /// </summary>
    internal sealed class AutoGuardContext : ApplicationContext
    {
        private const int HotKeyId = 0x5042;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModNoRepeat = 0x4000;
        private const int WmHotKey = 0x0312;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly AutoBoostPolicy _policy;
        private readonly int _intervalMs;
        private readonly bool _jsonEvents;
        private readonly GuardWindow _window;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _boostItem;
        private readonly System.Windows.Forms.Timer _timer;
        private bool _busy;
        private bool _exiting;
        private bool _hotKeyRegistered;
        private MainForm _mainForm;
        private int _lastPercent;
        private readonly int _periodicMinutes;
        private long _nextPeriodicUtcTicks;

        public AutoGuardContext(AutoBoostPolicy policy, int intervalMs, bool jsonEvents, int periodicMinutes)
        {
            if (policy == null) throw new ArgumentNullException("policy");
            if (intervalMs < 1000) throw new ArgumentOutOfRangeException("intervalMs");
            if (periodicMinutes < 0 || periodicMinutes > 1440) throw new ArgumentOutOfRangeException("periodicMinutes");
            _policy = policy;
            _intervalMs = intervalMs;
            _jsonEvents = jsonEvents;
            _periodicMinutes = periodicMinutes;
            if (periodicMinutes > 0) _nextPeriodicUtcTicks = DateTime.UtcNow.AddMinutes(periodicMinutes).Ticks;

            _window = new GuardWindow(this);
            IntPtr created = _window.Handle; // creates the window and registers the hotkey

            Icon icon = null;
            try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (icon == null) icon = SystemIcons.Application;

            _menu = new ContextMenuStrip();
            _boostItem = new ToolStripMenuItem("立即一键加速（Ctrl+Alt+B）");
            _boostItem.Click += delegate { TriggerBoost("menu"); };
            ToolStripMenuItem openItem = new ToolStripMenuItem("打开主窗口");
            openItem.Click += delegate { OpenMain(); };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出自动守护");
            exitItem.Click += delegate { ExitGuard(); };
            _menu.Items.Add(_boostItem);
            _menu.Items.Add(openItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(exitItem);
            if (!_hotKeyRegistered) _boostItem.Text = "立即一键加速";

            _tray = new NotifyIcon();
            _tray.Icon = icon;
            _tray.Text = "一键加速 · 自动守护";
            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += delegate { OpenMain(); };

            MemoryInfo initial = null;
            try { initial = BoostEngine.GetMemoryInfo(); } catch { }
            _lastPercent = initial != null ? initial.UsedPercent : 0;
            _tray.Text = FormatTip(_lastPercent, "守护中");
            try { _tray.Visible = true; } catch { }

            _timer = new System.Windows.Forms.Timer();
            _timer.Interval = intervalMs;
            _timer.Tick += OnTimerTick;
            _timer.Start();

            WriteEvent("{\"event\":\"guard_started\",\"threshold\":" + _policy.ThresholdPercent +
                       ",\"consecutive\":" + _policy.RequiredConsecutive +
                       ",\"interval_ms\":" + intervalMs +
                       ",\"cooldown_s\":" + ((long)_policy.Cooldown.TotalSeconds).ToString(CultureInfo.InvariantCulture) +
                       ",\"periodic_minutes\":" + periodicMinutes +
                       ",\"hotkey\":\"Ctrl+Alt+B\",\"hotkey_registered\":" + Bool(_hotKeyRegistered) + "}");
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            if (_busy || _exiting) return;
            MemoryInfo memory;
            try { memory = BoostEngine.GetMemoryInfo(); } catch { return; }
            _lastPercent = memory.UsedPercent;
            if (!_busy) _tray.Text = FormatTip(_lastPercent, "守护中");
            DateTime now = DateTime.UtcNow;
            if (_periodicMinutes > 0 && now.Ticks >= _nextPeriodicUtcTicks)
            {
                TriggerBoost("every");
                return;
            }
            if (_policy.Observe(memory.UsedPercent, now)) TriggerBoost("auto");
        }

        private void TriggerFromHotKey()
        {
            TriggerBoost("hotkey");
        }

        private void TriggerBoost(string source)
        {
            if (_busy || _exiting) return;
            _busy = true;
            if (_periodicMinutes > 0) _nextPeriodicUtcTicks = DateTime.UtcNow.AddMinutes(_periodicMinutes).Ticks;
            _boostItem.Enabled = false;
            _tray.Text = FormatTip(_lastPercent, "正在加速…");
            WriteEvent("{\"event\":\"boost_started\",\"source\":\"" + source + "\"}");
            ThreadPool.QueueUserWorkItem(delegate
            {
                BoostResult result = null;
                Exception failure = null;
                try { result = BoostEngine.Run(Path.GetTempPath(), null); }
                catch (Exception ex) { failure = ex; }
                try
                {
                    if (!_exiting && _window.IsHandleCreated)
                    {
                        _window.BeginInvoke(new Action(delegate { FinishBoost(result, failure); }));
                    }
                }
                catch { }
            });
        }

        private void FinishBoost(BoostResult result, Exception failure)
        {
            if (_exiting) return;
            _busy = false;
            _boostItem.Enabled = true;
            if (result == null)
            {
                string message = failure != null ? failure.Message : "未知错误";
                _tray.Text = FormatTip(_lastPercent, "加速失败");
                WriteEvent("{\"event\":\"boost_finished\",\"ok\":false,\"error\":\"" + JsonEscape(message) + "\"}");
                try
                {
                    _tray.ShowBalloonTip(2500, "一键加速 · 自动守护", "加速失败: " + message, ToolTipIcon.Warning);
                }
                catch { }
                return;
            }

            _lastPercent = result.After.UsedPercent;
            _tray.Text = FormatTip(_lastPercent, "已加速");
            WriteEvent("{\"event\":\"boost_finished\",\"ok\":true,\"before_percent\":" + result.Before.UsedPercent +
                       ",\"after_percent\":" + result.After.UsedPercent +
                       ",\"bytes_trimmed\":" + result.Trim.BytesTrimmed +
                       ",\"temp_bytes_cleaned\":" + result.Temp.BytesCleaned +
                       ",\"temp_files_cleaned\":" + result.Temp.FilesCleaned +
                       ",\"dns_flushed\":" + Bool(result.DnsFlushed) +
                       ",\"elapsed_ms\":" + ((long)result.Elapsed.TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + "}");
            string text = "内存 " + result.Before.UsedPercent + "% → " + result.After.UsedPercent +
                          "% · 整理 " + FormatMb(result.Trim.BytesTrimmed) +
                          " · DNS " + (result.DnsFlushed ? "已刷新" : "刷新失败");
            try { _tray.ShowBalloonTip(2500, "一键加速 · 自动守护", text, ToolTipIcon.None); }
            catch { }
        }

        private void OpenMain()
        {
            if (_exiting) return;
            if (_mainForm == null || _mainForm.IsDisposed)
            {
                _mainForm = new MainForm();
                _mainForm.FormClosed += delegate(object sender, FormClosedEventArgs e) { _mainForm = null; };
                _mainForm.Show();
                _mainForm.Activate();
            }
            else
            {
                if (_mainForm.WindowState == FormWindowState.Minimized)
                    _mainForm.WindowState = FormWindowState.Normal;
                _mainForm.Activate();
            }
        }

        private void ExitGuard()
        {
            if (_exiting) return;
            _exiting = true;
            try { _timer.Stop(); _timer.Dispose(); } catch { }
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            try { _menu.Dispose(); } catch { }
            try
            {
                if (_mainForm != null && !_mainForm.IsDisposed) _mainForm.Close();
            }
            catch { }
            try { _window.Close(); } catch { }
            ExitThread();
        }

        private void RegisterHotKeyFor(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return;
            _hotKeyRegistered = RegisterHotKey(handle, HotKeyId, ModControl | ModAlt | ModNoRepeat, (uint)Keys.B);
        }

        private void UnregisterHotKeyFor(IntPtr handle)
        {
            if (_hotKeyRegistered && handle != IntPtr.Zero)
            {
                try { UnregisterHotKey(handle, HotKeyId); } catch { }
            }
            _hotKeyRegistered = false;
        }

        private static string FormatTip(int percent, string suffix)
        {
            string text = "一键加速 · 内存 " + percent + "% · " + suffix;
            if (text.Length > 63) text = text.Substring(0, 63);
            return text;
        }

        private static string FormatMb(long bytes)
        {
            return (bytes / 1048576.0).ToString("0.##", CultureInfo.InvariantCulture) + " MB";
        }

        private static string Bool(bool value)
        {
            return value ? "true" : "false";
        }

        private void WriteEvent(string json)
        {
            if (!_jsonEvents) return;
            try
            {
                Console.WriteLine(json);
                Console.Out.Flush();
            }
            catch { }
        }

        private static string JsonEscape(string value)
        {
            if (value == null) return String.Empty;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ' || c > 127) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private sealed class GuardWindow : Form
        {
            private readonly AutoGuardContext _owner;

            public GuardWindow(AutoGuardContext owner)
            {
                _owner = owner;
                ShowInTaskbar = false;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                Location = new Point(-32000, -32000);
                Size = new Size(1, 1);
                TabStop = false;
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                _owner.RegisterHotKeyFor(Handle);
            }

            protected override void OnHandleDestroyed(EventArgs e)
            {
                _owner.UnregisterHotKeyFor(Handle);
                base.OnHandleDestroyed(e);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WmHotKey && m.WParam.ToInt64() == HotKeyId)
                {
                    _owner.TriggerFromHotKey();
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }
}
