using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class MenuActivatorForm : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        public MenuActivatorForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1, 1);
            BackColor = Color.Black;
            Opacity = 0.01;
            TabStop = false;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= WS_EX_TOOLWINDOW;
                return parameters;
            }
        }

        public void ActivateAt(NativeMethods.POINT point)
        {
            Location = new Point(point.X, point.Y);
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            uint foregroundProcessId;
            uint foregroundThread = NativeMethods.GetWindowThreadProcessId(foreground, out foregroundProcessId);
            uint currentThread = NativeMethods.GetCurrentThreadId();
            bool attached = false;
            if (foregroundThread != 0 && foregroundThread != currentThread)
            {
                attached = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
            }
            try
            {
                if (!Visible)
                {
                    Show();
                }
                Activate();
                BringToFront();
                NativeMethods.SetForegroundWindow(Handle);
            }
            finally
            {
                if (attached)
                {
                    NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
                }
            }
        }

        public void RestoreForeground(IntPtr restoreForegroundTo)
        {
            if (Visible)
            {
                Hide();
            }
            if (restoreForegroundTo != IntPtr.Zero && NativeMethods.IsWindow(restoreForegroundTo))
            {
                NativeMethods.SetForegroundWindow(restoreForegroundTo);
            }
        }
    }
}
