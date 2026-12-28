using System;
using System.Windows.Forms;

namespace SnapLite
{
    internal sealed class MessageWindow : NativeWindow, IDisposable
    {
        public event Action<int, IntPtr, IntPtr> MessageReceived;

        public MessageWindow()
        {
            CreateParams parameters = new CreateParams();
            parameters.Caption = "SnapLite.MessageWindow";
            CreateHandle(parameters);
        }

        protected override void WndProc(ref Message message)
        {
            Action<int, IntPtr, IntPtr> handler = MessageReceived;
            if (handler != null)
            {
                handler(message.Msg, message.WParam, message.LParam);
            }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }
}
