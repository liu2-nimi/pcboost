using System;
using System.Drawing;
using System.Windows.Forms;

namespace PCBoost
{
    internal sealed class SettingsForm : Form
    {
        private readonly float _s;
        private readonly TextBox _excludeBox;
        private readonly NumericUpDown _periodic;
        private readonly System.Collections.Generic.List<string> _pendingExclusions;

        public AppSettings Result { get; private set; }

        private int P(float value)
        {
            return (int)Math.Round(value * _s);
        }

        public SettingsForm(AppSettings current)
        {
            if (current == null) current = new AppSettings();
            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                _s = Math.Max(1f, Math.Min(3f, screen.DpiX / 96f));
            }
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            Text = "一键加速 · 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(245, 247, 250);
            ForeColor = Color.FromArgb(24, 34, 48);
            ClientSize = new Size(P(460), P(350));
            _pendingExclusions = new System.Collections.Generic.List<string>();

            Label title = new Label();
            title.Text = "清理设置";
            title.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(P(20), P(14));
            Controls.Add(title);

            Label label1 = new Label();
            label1.Text = "不关闭的进程（逗号、分号或换行分隔，写进程名，如 douyin、WeChat）：";
            label1.AutoSize = false;
            label1.Bounds = new Rectangle(P(20), P(56), P(420), P(24));
            Controls.Add(label1);

            _excludeBox = new TextBox();
            _excludeBox.Multiline = true;
            _excludeBox.ScrollBars = ScrollBars.Vertical;
            _excludeBox.AcceptsReturn = true;
            _excludeBox.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            _excludeBox.Bounds = new Rectangle(P(20), P(82), P(420), P(130));
            _excludeBox.Text = AppSettings.FormatExclusions(current.ExcludedProcesses);
            _excludeBox.AccessibleName = "不关闭的进程名单";
            Controls.Add(_excludeBox);

            Label hint = new Label();
            hint.Text = "一键加速、深度清洁和 Plus 都会跳过这些进程；系统保护名单不会被修改。";
            hint.AutoSize = false;
            hint.ForeColor = Color.FromArgb(85, 96, 112);
            hint.Bounds = new Rectangle(P(20), P(218), P(420), P(30));
            Controls.Add(hint);

            Label label2 = new Label();
            label2.Text = "自动守护周期（分钟，0 = 关闭；仅 --auto 守护时生效）：";
            label2.AutoSize = false;
            label2.Bounds = new Rectangle(P(20), P(252), P(420), P(24));
            Controls.Add(label2);

            _periodic = new NumericUpDown();
            _periodic.Minimum = 0;
            _periodic.Maximum = 1440;
            _periodic.Value = Math.Max(0, Math.Min(1440, current.PeriodicMinutes));
            _periodic.Bounds = new Rectangle(P(20), P(278), P(90), P(28));
            _periodic.AccessibleName = "自动守护周期分钟数";
            Controls.Add(_periodic);

            Button ok = new Button();
            ok.Text = "保存";
            ok.Bounds = new Rectangle(P(262), P(306), P(86), P(32));
            ok.Click += delegate { SaveAndClose(); };
            Controls.Add(ok);
            AcceptButton = ok;

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Bounds = new Rectangle(P(354), P(306), P(86), P(32));
            Controls.Add(cancel);
            CancelButton = cancel;
        }

        private void SaveAndClose()
        {
            AppSettings result = new AppSettings();
            result.ExcludedProcesses.AddRange(AppSettings.ParseExclusions(_excludeBox.Text));
            result.PeriodicMinutes = (int)_periodic.Value;
            Result = result;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
