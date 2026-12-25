using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PCBoost
{
    internal sealed class BoostButton : Button
    {
        private readonly Font _font = new Font("Microsoft YaHei UI", 14.5f, FontStyle.Bold, GraphicsUnit.Point);
        private readonly Font _plusFont = new Font("Microsoft YaHei UI", 12.5f, FontStyle.Bold, GraphicsUnit.Point);
        private bool _hover;
        private bool _pressed;
        private bool _busy;
        private bool _adminPlus;
        private float _spin;

        public BoostButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = "一键加速";
            AccessibleName = "一键加速";
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleDescription = "检查空闲后台进程并请你确认，然后整理内存、清理 24 小时前的临时文件并刷新 DNS 缓存";
        }

        public bool AdminPlus
        {
            get { return _adminPlus; }
            set
            {
                if (_adminPlus == value) return;
                _adminPlus = value;
                string label = LabelText;
                Text = label;
                AccessibleName = label;
                AccessibleDescription = value
                    ? "管理员模式 Plus：整理所有可访问进程的工作集，并调用 Windows 释放待机列表、低优先级待机列表和已修改页列表；空闲进程仍先确认；同时清理 24 小时前临时文件并刷新 DNS"
                    : "检查空闲后台进程并请你确认，然后整理内存、清理 24 小时前的临时文件并刷新 DNS 缓存";
                Invalidate();
            }
        }

        private string LabelText
        {
            get
            {
                if (_busy) return _adminPlus ? "Plus 加速中…" : "正在加速…";
                return _adminPlus ? "一键加速 Plus" : "一键加速";
            }
        }

        public bool Busy
        {
            get { return _busy; }
            set
            {
                if (_busy == value) return;
                _busy = value;
                string label = LabelText;
                Text = label;
                AccessibleName = label;
                Invalidate();
            }
        }

        public void AdvanceAnimation()
        {
            if (!_busy) return;
            _spin += 19f;
            if (_spin >= 360f) _spin -= 360f;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left) _pressed = true;
            Invalidate();
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 1 && Height > 1)
            {
                using (GraphicsPath path = Theme.RoundedRect(new RectangleF(0, 0, Width, Height), Height / 2f))
                {
                    Region oldRegion = Region;
                    Region = new Region(path);
                    if (oldRegion != null) oldRegion.Dispose();
                }
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAlias;

            float inset = Math.Max(1.5f, Height * 0.035f);
            RectangleF bounds = new RectangleF(inset, inset, Width - inset * 2f, Height - inset * 2f);
            using (GraphicsPath path = Theme.RoundedRect(bounds, bounds.Height / 2f))
            {
                Color top;
                Color bottom;
                if (_busy)
                {
                    top = Color.FromArgb(30, 65, 91);
                    bottom = Color.FromArgb(18, 43, 66);
                }
                else if (_pressed)
                {
                    top = Color.FromArgb(47, 201, 190);
                    bottom = Color.FromArgb(25, 158, 216);
                }
                else if (_hover)
                {
                    top = Color.FromArgb(126, 244, 232);
                    bottom = Color.FromArgb(83, 202, 246);
                }
                else
                {
                    top = Color.FromArgb(94, 234, 212);
                    bottom = Color.FromArgb(56, 189, 248);
                }

                using (LinearGradientBrush background = new LinearGradientBrush(bounds, top, bottom, 90f))
                {
                    graphics.FillPath(background, path);
                }

                if (!_busy && Focused && ShowFocusCues)
                {
                    RectangleF focusRect = RectangleF.Inflate(bounds, -3f, -3f);
                    using (GraphicsPath focusPath = Theme.RoundedRect(focusRect, focusRect.Height / 2f))
                    using (Pen focusPen = new Pen(Color.FromArgb(190, 255, 255, 255),
                        Math.Max(1.5f, Height * 0.025f)))
                    {
                        graphics.DrawPath(focusPen, focusPath);
                    }
                }
            }

            Color ink = _busy ? Color.FromArgb(156, 205, 235) : Color.FromArgb(4, 24, 37);
            string label = LabelText;
            Font activeFont = _adminPlus ? _plusFont : _font;
            SizeF textSize = graphics.MeasureString(label, activeFont);
            float iconSize = Height * 0.34f;
            float gap = Height * 0.14f;
            float contentWidth = iconSize + gap + textSize.Width;
            float startX = (Width - contentWidth) / 2f;
            float centerY = Height / 2f + ((_pressed && !_busy) ? 1f : 0f);

            if (_busy)
            {
                float spinThickness = Math.Max(2.2f, Height * 0.04f);
                float spinSize = iconSize * 0.62f;
                RectangleF spinRect = new RectangleF(
                    startX + (iconSize - spinSize) / 2f,
                    centerY - spinSize / 2f,
                    spinSize, spinSize);
                using (Pen pen = new Pen(ink, spinThickness))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    graphics.DrawArc(pen, spinRect, _spin, 250f);
                }
            }
            else
            {
                Theme.DrawBolt(graphics, startX + iconSize / 2f, centerY, iconSize, ink);
            }

            using (SolidBrush textBrush = new SolidBrush(ink))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Near;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags = StringFormatFlags.NoWrap;
                graphics.DrawString(label, activeFont, textBrush,
                    startX + iconSize + gap, centerY - 0.5f, format);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _font.Dispose();
                _plusFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class MiniButton : Button
    {
        private readonly bool _isClose;
        private bool _hover;

        public MiniButton(bool isClose)
        {
            _isClose = isClose;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = String.Empty;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = isClose ? "关闭" : "最小化";
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float size = Math.Min(Width, Height) - 2f;
            RectangleF circle = new RectangleF((Width - size) / 2f, (Height - size) / 2f, size, size);
            if (_hover)
            {
                Color fill = _isClose ? Color.FromArgb(210, 220, 68, 80) : Color.FromArgb(30, 255, 255, 255);
                using (SolidBrush brush = new SolidBrush(fill))
                {
                    graphics.FillEllipse(brush, circle);
                }
            }
            if (Focused && ShowFocusCues)
            {
                using (Pen focusPen = new Pen(Color.FromArgb(170, 160, 215, 250), 1.4f))
                {
                    graphics.DrawEllipse(focusPen, circle);
                }
            }

            Color ink = _hover && _isClose ? Color.White : Color.FromArgb(176, 191, 217, 239);
            using (Pen pen = new Pen(ink, Math.Max(1.6f, Width * 0.055f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float cx = Width / 2f;
                float cy = Height / 2f;
                float arm = Width * 0.17f;
                if (_isClose)
                {
                    graphics.DrawLine(pen, cx - arm, cy - arm, cx + arm, cy + arm);
                    graphics.DrawLine(pen, cx + arm, cy - arm, cx - arm, cy + arm);
                }
                else
                {
                    graphics.DrawLine(pen, cx - arm, cy + arm * 0.2f, cx + arm, cy + arm * 0.2f);
                }
            }
        }
    }

    internal sealed class ContinuousToggle : CheckBox
    {
        private readonly Font _font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold, GraphicsUnit.Point);
        private bool _hover;
        private bool _adminPlus;

        public ContinuousToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            AutoSize = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = "持续优化";
            UseMnemonic = false;
            AccessibleRole = AccessibleRole.CheckButton;
            UpdateAccessibleState();
        }

        public bool AdminPlus
        {
            get { return _adminPlus; }
            set
            {
                if (_adminPlus == value) return;
                _adminPlus = value;
                UpdateAccessibleState();
                Invalidate();
            }
        }

        private void UpdateAccessibleState()
        {
            string label = _adminPlus ? "持续优化 Plus" : "持续优化";
            Text = label;
            AccessibleName = label;
            AccessibleDescription = _adminPlus
                ? "管理员模式 Plus：已获管理员授权；每轮约 1 秒自动整理，并定期执行系统级待机列表清理；仍不会关闭进程"
                : "开启后每轮安全整理完成约 1 秒后自动再次整理内存、清理 24 小时前的临时文件并刷新 DNS；不会关闭进程";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _font.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            UpdateAccessibleState();
            Invalidate();
            base.OnCheckedChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF pill = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (GraphicsPath path = Theme.RoundedRect(pill, pill.Height / 2f))
            {
                if (Checked)
                {
                    using (LinearGradientBrush fill = new LinearGradientBrush(pill,
                        Color.FromArgb(94, 234, 212), Color.FromArgb(56, 189, 248), 45f))
                    {
                        graphics.FillPath(fill, path);
                    }
                    using (Pen rim = new Pen(Color.FromArgb(90, 150, 238, 255), 1f))
                    {
                        graphics.DrawPath(rim, path);
                    }
                }
                else
                {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(_hover ? 42 : 24, 255, 255, 255)))
                    {
                        graphics.FillPath(fill, path);
                    }
                    using (Pen border = new Pen(Color.FromArgb(_hover ? 100 : 56, 145, 195, 230), 1f))
                    {
                        graphics.DrawPath(border, path);
                    }
                }
                if (Focused && ShowFocusCues)
                {
                    RectangleF focusRect = new RectangleF(pill.X + 3f, pill.Y + 3f,
                        pill.Width - 6f, pill.Height - 6f);
                    using (GraphicsPath focusPath = Theme.RoundedRect(focusRect, focusRect.Height / 2f))
                    using (Pen focusPen = new Pen(Checked ? Color.FromArgb(6, 27, 42) : Color.FromArgb(190, 220, 240, 255), 1.2f))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        graphics.DrawPath(focusPen, focusPath);
                    }
                }
            }

            string baseLabel = _adminPlus ? "持续优化 Plus" : "持续优化";
            string label = Checked ? baseLabel + " · 开" : baseLabel;
            Color ink = Checked ? Color.FromArgb(4, 24, 37) : Color.FromArgb(195, 205, 222, 238);
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
            using (SolidBrush textBrush = new SolidBrush(ink))
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                graphics.DrawString(label, _font, textBrush, new RectangleF(0, 0, Width, Height), format);
            }
        }
    }

    internal sealed class DeepCleanButton : Button
    {
        private readonly Font _font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold, GraphicsUnit.Point);
        private bool _hover;
        private bool _adminPlus;

        public DeepCleanButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            AutoSize = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = "深度清洁";
            UseMnemonic = false;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "深度清洁";
            AccessibleDescription = "列出并关闭除系统应用外的全部应用（含前台窗口；不会关闭系统进程）；关闭前会列出清单并请你确认";
        }

        public bool AdminPlus
        {
            get { return _adminPlus; }
            set
            {
                if (_adminPlus == value) return;
                _adminPlus = value;
                string label = value ? "深度清洁 Plus" : "深度清洁";
                Text = label;
                AccessibleName = label;
                AccessibleDescription = value
                    ? "管理员模式 Plus：跨所有交互会话列出非系统应用（系统会话 0 和受保护进程除外）；默认否；确认并逐一复核后才关闭"
                    : "列出并关闭除系统应用外的全部应用（含前台窗口；不会关闭系统进程）；关闭前会列出清单并请你确认";
                Invalidate();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _font.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            RectangleF pill = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            Color accent = Theme.Warning;
            bool hot = _hover && Enabled;
            using (GraphicsPath path = Theme.RoundedRect(pill, pill.Height / 2f))
            {
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(Enabled ? (hot ? 56 : 22) : 10, accent)))
                {
                    graphics.FillPath(fill, path);
                }
                using (Pen border = new Pen(Color.FromArgb(Enabled ? (hot ? 175 : 86) : 32, accent), 1f))
                {
                    graphics.DrawPath(border, path);
                }
                if (Focused && ShowFocusCues)
                {
                    RectangleF focusRect = new RectangleF(pill.X + 3f, pill.Y + 3f,
                        pill.Width - 6f, pill.Height - 6f);
                    using (GraphicsPath focusPath = Theme.RoundedRect(focusRect, focusRect.Height / 2f))
                    using (Pen focusPen = new Pen(Color.FromArgb(210, accent), 1.2f))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        graphics.DrawPath(focusPen, focusPath);
                    }
                }
            }

            Color ink = Enabled ? Color.FromArgb(255, 213, 155) : Color.FromArgb(115, Theme.TextMuted);
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
            using (SolidBrush textBrush = new SolidBrush(ink))
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                graphics.DrawString(Text, _font, textBrush, new RectangleF(0, 0, Width, Height), format);
            }
        }
    }

    internal sealed class AdminToggle : CheckBox
    {
        private readonly Font _font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold, GraphicsUnit.Point);
        private bool _hover;

        public AdminToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            AutoSize = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = "管理员模式";
            UseMnemonic = false;
            AccessibleRole = AccessibleRole.CheckButton;
            AccessibleName = "管理员模式";
            AccessibleDescription = "开启后弹出 Windows UAC 授权并以管理员身份重启；一键加速、持续优化、深度清洁升级为 Plus：可清理系统待机列表等内存区，深度清洁可覆盖其他登录账户的无窗口应用；仍需确认，不会自动关闭进程";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _font.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            string label = Checked ? "管理员模式 · 开" : "管理员模式";
            Text = label;
            AccessibleName = label;
            Invalidate();
            base.OnCheckedChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            bool enabled = Enabled;
            Color accent = Theme.Warning;
            RectangleF pill = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (GraphicsPath path = Theme.RoundedRect(pill, pill.Height / 2f))
            {
                if (Checked)
                {
                    using (LinearGradientBrush fill = new LinearGradientBrush(pill,
                        enabled ? Color.FromArgb(253, 230, 138) : Color.FromArgb(110, 98, 62),
                        enabled ? Color.FromArgb(245, 158, 11) : Color.FromArgb(80, 67, 42), 45f))
                    {
                        graphics.FillPath(fill, path);
                    }
                    using (Pen rim = new Pen(Color.FromArgb(enabled ? 130 : 55, 255, 224, 150), 1f))
                    {
                        graphics.DrawPath(rim, path);
                    }
                }
                else
                {
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(enabled ? (_hover ? 34 : 16) : 8, accent)))
                    {
                        graphics.FillPath(fill, path);
                    }
                    using (Pen border = new Pen(Color.FromArgb(enabled ? (_hover ? 125 : 72) : 30, accent), 1f))
                    {
                        graphics.DrawPath(border, path);
                    }
                }
                if (Focused && ShowFocusCues)
                {
                    RectangleF focusRect = new RectangleF(pill.X + 3f, pill.Y + 3f,
                        pill.Width - 6f, pill.Height - 6f);
                    using (GraphicsPath focusPath = Theme.RoundedRect(focusRect, focusRect.Height / 2f))
                    using (Pen focusPen = new Pen(Checked ? Color.FromArgb(58, 38, 7) : Color.FromArgb(200, accent), 1.2f))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        graphics.DrawPath(focusPen, focusPath);
                    }
                }
            }

            string label = Checked ? "管理员模式 · 开" : "管理员模式";
            Color ink = Checked
                ? (enabled ? Color.FromArgb(37, 24, 4) : Color.FromArgb(70, 56, 30))
                : (enabled ? Color.FromArgb(232, 211, 165) : Color.FromArgb(125, 117, 100));
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
            using (SolidBrush textBrush = new SolidBrush(ink))
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                graphics.DrawString(label, _font, textBrush, new RectangleF(0, 0, Width, Height), format);
            }
        }
    }

    internal sealed class SettingsButton : Button
    {
        private readonly Font _font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold, GraphicsUnit.Point);
        private bool _hover;

        public SettingsButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            AutoSize = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            UseVisualStyleBackColor = false;
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = "设置";
            UseMnemonic = false;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "设置";
            AccessibleDescription = "打开设置：管理不关闭的进程排除名单和自动守护周期";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _font.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { _hover = false; Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color accent = Theme.Accent;
            bool hot = _hover && Enabled;
            RectangleF pill = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            using (GraphicsPath path = Theme.RoundedRect(pill, pill.Height / 2f))
            {
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(Enabled ? (hot ? 54 : 22) : 10, accent)))
                    graphics.FillPath(fill, path);
                using (Pen border = new Pen(Color.FromArgb(Enabled ? (hot ? 170 : 82) : 30, accent), 1f))
                    graphics.DrawPath(border, path);
                if (Focused && ShowFocusCues)
                {
                    RectangleF focusRect = new RectangleF(pill.X + 3f, pill.Y + 3f, pill.Width - 6f, pill.Height - 6f);
                    using (GraphicsPath focusPath = Theme.RoundedRect(focusRect, focusRect.Height / 2f))
                    using (Pen focusPen = new Pen(Color.FromArgb(210, accent), 1.2f))
                    {
                        focusPen.DashStyle = DashStyle.Dot;
                        graphics.DrawPath(focusPen, focusPath);
                    }
                }
            }
            Color ink = Enabled ? Color.FromArgb(190, 235, 255) : Color.FromArgb(110, Theme.TextMuted);
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
            using (SolidBrush textBrush = new SolidBrush(ink))
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                graphics.DrawString(Text, _font, textBrush, new RectangleF(0, 0, Width, Height), format);
            }
        }
    }

    internal sealed class ProgressStrip : Control
    {
        private float _value;

        public ProgressStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = false;
            AccessibleRole = AccessibleRole.Indicator;
            AccessibleName = "加速进度";
        }

        public float Value
        {
            get { return _value; }
            set
            {
                float clamped = Math.Max(0f, Math.Min(1f, value));
                if (Math.Abs(clamped - _value) < 0.0005f) return;
                _value = clamped;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            if (_value <= 0.005f) return;

            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float fillWidth = Math.Max(4f, Width * Math.Min(1f, _value));
            RectangleF fill = new RectangleF(0f, 0f, fillWidth, Height);
            using (GraphicsPath path = Theme.RoundedRect(fill, Height / 2f))
            using (LinearGradientBrush brush = new LinearGradientBrush(fill,
                Color.FromArgb(94, 234, 212), Color.FromArgb(56, 189, 248), 0f))
            {
                graphics.FillPath(brush, path);
            }
        }
    }

    internal sealed class GaugeControl : Control
    {
        private float _percent;
        private MemoryInfo _memory = new MemoryInfo();
        private string _lastAccessible = String.Empty;

        public GaugeControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
            AccessibleRole = AccessibleRole.StaticText;
            SetPercent(0f, _memory);
        }

        public void SetPercent(float percent, MemoryInfo memory)
        {
            if (percent < 0f) percent = 0f;
            if (percent > 100f) percent = 100f;
            bool changed = Math.Abs(percent - _percent) > 0.005f;
            _percent = percent;
            if (memory != null) _memory = memory;
            UpdateAccessible();
            if (changed) Invalidate();
        }

        private void UpdateAccessible()
        {
            int shown = (int)Math.Round(_percent);
            string description = "总计 " + Theme.FormatBytes((long)_memory.TotalBytes) +
                "，可用 " + Theme.FormatBytes((long)_memory.AvailableBytes);
            string name = "内存占用 " + shown + "%，" + StateFor(shown);
            string combined = name + "|" + description;
            if (combined == _lastAccessible) return;
            _lastAccessible = combined;
            AccessibleName = name;
            AccessibleDescription = description;
        }

        private static string StateFor(int percent)
        {
            if (percent <= 60) return "运行流畅";
            if (percent <= 80) return "状态良好";
            return "内存偏高";
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics graphics = pevent.Graphics;
            MainForm form = Parent as MainForm;
            if (form != null) form.PaintBackdropFor(this, graphics);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAlias;

            float width = ClientSize.Width;
            float height = ClientSize.Height;
            float scale = Math.Min(width, height) / 224f;
            float cx = width / 2f;
            float cy = height / 2f;
            float radius = 82f * scale;
            float thickness = 11f * scale;

            float innerRadius = radius - thickness / 2f - 7f * scale;
            RectangleF disc = new RectangleF(cx - innerRadius, cy - innerRadius, innerRadius * 2f, innerRadius * 2f);
            using (LinearGradientBrush discBrush = new LinearGradientBrush(disc,
                Color.FromArgb(175, 31, 57, 89), Color.FromArgb(150, 12, 26, 47), 55f))
            {
                graphics.FillEllipse(discBrush, disc);
            }
            using (Pen discBorder = new Pen(Color.FromArgb(28, 166, 215, 250), 1f * scale))
            {
                graphics.DrawEllipse(discBorder, disc);
            }

            RectangleF ring = new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f);
            using (Pen trackPen = new Pen(Color.FromArgb(38, 126, 166, 208), thickness))
            {
                trackPen.StartCap = LineCap.Round;
                trackPen.EndCap = LineCap.Round;
                graphics.DrawEllipse(trackPen, ring);
            }

            float sweep = Math.Min(359.9f, 360f * _percent / 100f);
            if (sweep > 0.4f)
            {
                using (LinearGradientBrush arcBrush = new LinearGradientBrush(ring,
                    Color.FromArgb(94, 234, 212), Color.FromArgb(56, 189, 248), 50f))
                {
                    using (Pen glowPen = new Pen(Color.FromArgb(34, 56, 189, 248), thickness * 1.9f))
                    {
                        glowPen.StartCap = LineCap.Round;
                        glowPen.EndCap = LineCap.Round;
                        graphics.DrawArc(glowPen, ring, -90f, sweep);
                    }
                    using (Pen arcPen = new Pen(arcBrush, thickness))
                    {
                        arcPen.StartCap = LineCap.Round;
                        arcPen.EndCap = LineCap.Round;
                        graphics.DrawArc(arcPen, ring, -90f, sweep);
                    }

                    if (_percent < 99.95f)
                    {
                        double startRadians = (-90.0 - 1.2) * Math.PI / 180.0;
                        double endRadians = (-90.0 + sweep + 1.2) * Math.PI / 180.0;
                        float capRadius = thickness * 0.42f;
                        using (SolidBrush capBrush = new SolidBrush(Color.FromArgb(94, 234, 212)))
                        {
                            graphics.FillEllipse(capBrush,
                                (float)(cx + radius * Math.Cos(startRadians)) - capRadius,
                                (float)(cy + radius * Math.Sin(startRadians)) - capRadius,
                                capRadius * 2f, capRadius * 2f);
                        }
                        using (SolidBrush capBrush = new SolidBrush(Color.FromArgb(56, 189, 248)))
                        {
                            graphics.FillEllipse(capBrush,
                                (float)(cx + radius * Math.Cos(endRadians)) - capRadius,
                                (float)(cy + radius * Math.Sin(endRadians)) - capRadius,
                                capRadius * 2f, capRadius * 2f);
                        }
                    }
                }
            }

            int shown = (int)Math.Round(_percent);
            string state = StateFor(shown);
            Color stateColor = shown <= 60
                ? Color.FromArgb(94, 234, 212)
                : (shown <= 80 ? Color.FromArgb(125, 211, 252) : Color.FromArgb(251, 191, 36));

            using (Font bigFont = new Font("Microsoft YaHei UI", 34f, FontStyle.Bold, GraphicsUnit.Point))
            using (Font percentFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold, GraphicsUnit.Point))
            using (Font captionFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point))
            using (Font stateFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point))
            using (SolidBrush white = new SolidBrush(Theme.TextPrimary))
            using (SolidBrush muted = new SolidBrush(Color.FromArgb(165, 190, 214)))
            using (SolidBrush stateBrush = new SolidBrush(stateColor))
            using (StringFormat centered = new StringFormat())
            {
                centered.Alignment = StringAlignment.Center;
                centered.LineAlignment = StringAlignment.Center;
                centered.FormatFlags = StringFormatFlags.NoWrap;

                string number = shown.ToString();
                SizeF numberSize = graphics.MeasureString(number, bigFont, 1000, StringFormat.GenericTypographic);
                SizeF percentSize = graphics.MeasureString("%", percentFont, 1000, StringFormat.GenericTypographic);
                float numberWidth = Math.Max(numberSize.Width, bigFont.Size * 1.1f * graphics.DpiY / 72f);
                float totalWidth = numberWidth + percentSize.Width * 0.82f;
                float numberLeft = cx - totalWidth / 2f;
                float numberCenterY = cy - 13f * scale;

                RectangleF numberRect = new RectangleF(numberLeft, numberCenterY - 31f * scale,
                    numberWidth + 4f * scale, 62f * scale);
                StringFormat near = new StringFormat();
                near.Alignment = StringAlignment.Center;
                near.LineAlignment = StringAlignment.Center;
                near.FormatFlags = StringFormatFlags.NoWrap;
                graphics.DrawString(number, bigFont, white, numberRect, near);
                near.Dispose();

                RectangleF percentRect = new RectangleF(
                    numberLeft + numberWidth - 2f * scale,
                    numberCenterY + 12f * scale,
                    percentSize.Width + 8f * scale, 28f * scale);
                StringFormat nearSmall = new StringFormat();
                nearSmall.Alignment = StringAlignment.Near;
                nearSmall.LineAlignment = StringAlignment.Center;
                nearSmall.FormatFlags = StringFormatFlags.NoWrap;
                graphics.DrawString("%", percentFont, muted, percentRect, nearSmall);
                nearSmall.Dispose();

                RectangleF captionRect = new RectangleF(cx - 58f * scale, cy + 22f * scale,
                    116f * scale, 20f * scale);
                graphics.DrawString("内存占用", captionFont, muted, captionRect, centered);

                RectangleF stateRect = new RectangleF(cx - 62f * scale, cy + 40f * scale,
                    124f * scale, 20f * scale);
                graphics.DrawString(state, stateFont, stateBrush, stateRect, centered);
            }
        }
    }
}
