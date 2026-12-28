using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class PickHintForm : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const string HintText = "点选窗口置顶：左键点击目标窗口，右键或 Esc 取消";

        public PickHintForm()
        {
            Text = "SnapLite 点选提示";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = Color.FromArgb(19, 56, 115);

            Label label = new Label();
            label.AutoSize = true;
            label.Padding = new Padding(16, 9, 16, 9);
            label.Margin = new Padding(0);
            label.ForeColor = Color.White;
            label.BackColor = Color.FromArgb(19, 56, 115);
            label.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            label.Text = HintText;
            Controls.Add(label);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
                return parameters;
            }
        }

        public void ShowHint()
        {
            if (!Visible)
            {
                Show();
            }
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + 36);
            TopMost = true;
        }
    }
}
