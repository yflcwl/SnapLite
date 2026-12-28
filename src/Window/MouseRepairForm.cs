using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class MouseRepairForm : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;

        public MouseRepairForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1, 1);
            BackColor = Color.Black;
            Opacity = 0.01;
            TabStop = false;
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

        public void CoverAt(NativeMethods.POINT point)
        {
            Location = new Point(point.X - 3, point.Y - 3);
            if (!Visible)
            {
                Show();
            }
            TopMost = true;
        }

        public void HideCover()
        {
            if (Visible)
            {
                Hide();
            }
        }
    }
}
